using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Infrastructure.Models;
using EmmaLykkeMadBlog.Repositories.Interfaces;
using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace EmmaLykkeMadBlog.Services;

// All rules for what an admin may save live here. The form and the controller trust nothing and check nothing.
// Errors are codes keyed by field (e.g. "Ingredients[2].Unit"), so the page chooses the wording.
public class AdminRecipeService(
    IAdminRecipeRepository recipes, IBlogRepository blog, IMediaStorage media, IMemoryCache cache, TimeProvider clock,
    ILogger<AdminRecipeService> logger) : IAdminRecipeService
{
    private const int MaxIngredients = 60;
    private const int MaxSteps = 40;
    private const int MaxTips = 20;
    private const int MaxTipLength = 500;
    private const int MaxTags = 100;
    private const int MaxSlugLength = 100;
    private static readonly string[] ReservedSlugs = ["home"];

    public async Task<AdminRecipeSaveResult> CreateAsync(Guid adminId, AdminRecipeSaveRequest request, CancellationToken ct)
    {
        var errors = Validate(request);

        var categoryId = await recipes.GetCategoryIdBySlugAsync(request.CategorySlug?.Trim() ?? "", ct);
        if (categoryId is null) AddError(errors, "CategorySlug", "not_found");

        await ValidateTagsAsync(request.TagIds, errors, ct);

        await ValidateReferencesAsync(
            request.References,
            null,
            errors,
            ct);

        if (errors.Count > 0 || categoryId is null) return Failed(errors);

        var slug = await MakeUniqueSlugAsync(request.Title, ct);
        var recipe = ToEntity(request, categoryId.Value, slug, clock.GetUtcNow().UtcDateTime);

        recipes.Add(recipe);
        try
        {
            await recipes.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            AddError(errors, "Recipe", "concurrent_change");
            return Failed(errors);
        }
        catch (DbUpdateException ex)
            when (ex.InnerException is PostgresException pg &&
                  pg.SqlState is "23503" or "23505")
        {
            logger.LogWarning(
                "Recipe save conflict: {SqlState}",
                pg.SqlState);

            AddError(errors, "Recipe", "concurrent_change");
            return Failed(errors);
        }

        Forget(recipe.Slug);
        logger.LogInformation("Admin {UserId} created recipe {RecipeId}", adminId, recipe.Id);
        return new AdminRecipeSaveResult(
            new AdminRecipeSaveResponse(recipe.Id, recipe.Slug),
            new Dictionary<string, string[]>());
    }

    // ---------- Validation ----------

    private static Dictionary<string, List<string>> Validate(AdminRecipeSaveRequest r)
    {
        var errors = new Dictionary<string, List<string>>();

        CheckText(errors, "Title", r.Title, 200, required: true);
        CheckText(errors, "ShortDescription", r.ShortDescription, 500, required: true);
        CheckText(errors, "Introduction", r.Introduction, 5000, required: false, multiline: true);


        CheckRange(errors, "PrepMinutes", r.PrepMinutes, 0, 1440);
        CheckRange(errors, "CookMinutes", r.CookMinutes, 0, 1440);
        CheckRange(errors, "Servings", r.Servings, 1, 100);

        CheckNutrition(errors, "Calories", r.Calories);
        CheckNutrition(errors, "ProteinG", r.ProteinG);
        CheckNutrition(errors, "CarbsG", r.CarbsG);
        CheckNutrition(errors, "FatG", r.FatG);
        CheckNutrition(errors, "FiberG", r.FiberG);
        CheckNutrition(errors, "SugarG", r.SugarG);
        CheckNutrition(errors, "SaltG", r.SaltG);
        CheckNutrition(errors, "SaturatedFatG", r.SaturatedFatG);

        // Empty rows (the extra box at the end of the form) are ignored. Row numbers keep their place.
        var ingredients = r.Ingredients ?? new List<AdminRecipeIngredientRequest>();
        var ingredientCount = 0;

        for (var i = 0; i < ingredients.Count; i++)
        {
            var item = ingredients[i];
            if (IsEmpty(item)) continue;

            ingredientCount++;
            var key = $"Ingredients[{i}]";

            CheckText(errors, $"{key}.Name", item.Name, 200, required: true);
            CheckText(errors, $"{key}.Note", item.Note, 200, required: false);
            CheckText(errors, $"{key}.GroupName", item.GroupName, 100, required: false);

            if (item.Amount is { } amount && (amount <= 0 || amount > 100_000))
                AddError(errors, $"{key}.Amount", "out_of_range");

            if (!string.IsNullOrWhiteSpace(item.Unit))
            {
                if (!RecipeUnits.All.Contains(item.Unit)) AddError(errors, $"{key}.Unit", "invalid");
                if (item.Amount is null) AddError(errors, $"{key}.Amount", "required");
            }
        }

        if (ingredientCount == 0) AddError(errors, "Ingredients", "required");
        if (ingredientCount > MaxIngredients) AddError(errors, "Ingredients", "too_many");

        var steps = r.Steps ?? new List<string>();
        var stepCount = 0;

        for (var i = 0; i < steps.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(steps[i])) continue;

            stepCount++;
            CheckText(errors, $"Steps[{i}]", steps[i], 2000, required: true, multiline: true);
        }

        if (stepCount == 0) AddError(errors, "Steps", "required");
        if (stepCount > MaxSteps) AddError(errors, "Steps", "too_many");

        // Tips are optional. Empty rows are ignored and row numbers keep their place.
        var tips = r.Tips ?? new List<string>();
        var tipCount = 0;

        for (var i = 0; i < tips.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(tips[i])) continue;

            tipCount++;
            CheckText(errors, $"Tips[{i}]", tips[i], MaxTipLength, required: true);
        }

        if (tipCount > MaxTips) AddError(errors, "Tips", "too_many");

        return errors;
    }

    private async Task ValidateTagsAsync(
        List<int>? tagIds,
        Dictionary<string, List<string>> errors,
        CancellationToken ct)
    {
        // Older clients may omit the collection.
        if (tagIds is null || tagIds.Count == 0)
            return;

        if (tagIds.Count > MaxTags)
        {
            AddError(errors, "TagIds", "too_many");
            return;
        }

        if (tagIds.Any(id => id <= 0))
        {
            AddError(errors, "TagIds", "invalid");
            return;
        }

        if (tagIds.Distinct().Count() != tagIds.Count)
        {
            AddError(errors, "TagIds", "duplicate");
            return;
        }

        var existing = await recipes.GetExistingTagIdsAsync(
            tagIds, ct);

        if (!tagIds.ToHashSet().SetEquals(existing))
            AddError(errors, "TagIds", "not_found");
    }

    private static bool IsEmpty(AdminRecipeIngredientRequest? item) =>
        item is null ||
        (string.IsNullOrWhiteSpace(item.Name) && item.Amount is null &&
         string.IsNullOrWhiteSpace(item.Unit) && string.IsNullOrWhiteSpace(item.Note));

    private static void CheckText(
        Dictionary<string, List<string>> errors, string key, string? value, int maxLength,
        bool required, bool multiline = false)
    {
        var text = value?.Trim();

        if (string.IsNullOrEmpty(text))
        {
            if (required) AddError(errors, key, "required");
            return;
        }

        if (text.Length > maxLength) AddError(errors, key, "too_long");

        // Plain text only: no control characters (line breaks are allowed in long texts).
        if (text.Any(c => char.IsControl(c) && !(multiline && c is '\n' or '\r' or '\t')))
            AddError(errors, key, "invalid");
    }

    private static void CheckRange(Dictionary<string, List<string>> errors, string key, int value, int min, int max)
    {
        if (value < min || value > max) AddError(errors, key, "out_of_range");
    }

    private static void CheckNutrition(Dictionary<string, List<string>> errors, string key, decimal? value)
    {
        if (value is { } v && (v < 0 || v > 10_000)) AddError(errors, key, "out_of_range");
    }

    private static void AddError(Dictionary<string, List<string>> errors, string key, string code)
    {
        if (!errors.TryGetValue(key, out var codes)) errors[key] = codes = new List<string>();
        if (!codes.Contains(code)) codes.Add(code);
    }

    private static AdminRecipeSaveResult Failed(Dictionary<string, List<string>> errors) =>
        new(null, errors.ToDictionary(e => e.Key, e => e.Value.ToArray()));

    // ---------- Building the recipe ----------

        private static Recipe ToEntity(AdminRecipeSaveRequest r, int categoryId, string slug, DateTime now)
    {
        var recipe = new Recipe { Slug = slug, CreatedAt = now };
        ApplyTo(recipe, r, categoryId, now);
        return recipe;
    }

    // Used for new and existing recipes. The slug and the created date are never touched here.
    private static void ApplyTo(Recipe recipe, AdminRecipeSaveRequest r, int categoryId, DateTime now)
    {
        var ingredients = r.Ingredients.Where(i => !IsEmpty(i)).ToList();
        var steps = r.Steps.Where(s => !string.IsNullOrWhiteSpace(s)).ToList();

        recipe.Title = r.Title.Trim();
        recipe.ShortDescription = r.ShortDescription.Trim();
        recipe.Introduction = string.IsNullOrWhiteSpace(r.Introduction) ? null : r.Introduction.Trim();
        recipe.CategoryId = categoryId;
        recipe.PrepTimeMinutes = r.PrepMinutes;
        recipe.CookTimeMinutes = r.CookMinutes;
        recipe.Servings = r.Servings;
        recipe.Calories = r.Calories;
        recipe.ProteinG = r.ProteinG;
        recipe.CarbsG = r.CarbsG;
        recipe.FatG = r.FatG;
        recipe.FiberG = r.FiberG;
        recipe.SugarG = r.SugarG;
        recipe.SaltG = r.SaltG;
        recipe.SaturatedFatG = r.SaturatedFatG;
        recipe.IsPublished = r.IsPublished;
        recipe.IsFavorite = r.IsFavorite;

        ApplyTags(recipe, r.TagIds);
        ApplyReferences(recipe, r.References);

        recipe.UpdatedAt = now > recipe.UpdatedAt.AddTicks(10) ? now : recipe.UpdatedAt.AddTicks(10);

        // The published date is set the first time the recipe goes live and kept after that.
        if (r.IsPublished && recipe.PublishedAt is null) recipe.PublishedAt = now;

        // Tips are replaced as a whole.
        var tips = (r.Tips ?? new List<string>()).Where(t => !string.IsNullOrWhiteSpace(t)).ToList();
        recipe.Tips.Clear();
        recipe.Tips.AddRange(tips.Select((text, index) => new RecipeTip
        {
            SortOrder = index,
            Text = text.Trim()
        }));

        // Ingredients and steps are replaced as a whole.
        recipe.Ingredients.Clear();
        recipe.Ingredients.AddRange(ingredients.Select((item, index) => new RecipeIngredient
        {
            Name = item.Name.Trim(),
            Amount = item.Amount,
            Unit = string.IsNullOrWhiteSpace(item.Unit) ? null : item.Unit,
            Note = string.IsNullOrWhiteSpace(item.Note) ? null : item.Note.Trim(),
            GroupName = string.IsNullOrWhiteSpace(item.GroupName) ? null : item.GroupName.Trim(),
            SortOrder = index
        }));

        recipe.Steps.Clear();
        recipe.Steps.AddRange(steps.Select((text, index) => new RecipeStep
        {
            StepNumber = index + 1,
            Instruction = text.Trim()
        }));
    }

    private static bool TryNormalizeReferenceUrl(
        string? value,
        out string normalized)
    {
        normalized = "";

        if (string.IsNullOrWhiteSpace(value))
            return false;

        var text = value.Trim();

        if (text.Length > RecipeReferenceRules.MaxUrlLength ||
            text.Any(c => char.IsControl(c) ||
                          char.IsWhiteSpace(c)) ||
            text.Contains('\\'))
        {
            return false;
        }

        if (!Uri.TryCreate(
                text,
                UriKind.Absolute,
                out var uri) ||
            !uri.IsWellFormedOriginalString() ||
            !string.Equals(
                uri.Scheme,
                Uri.UriSchemeHttps,
                StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrWhiteSpace(uri.Host) ||
            !string.IsNullOrEmpty(uri.UserInfo))
        {
            return false;
        }

        // External links should use a website hostname.
        // Do not accept local hostnames or raw IP addresses.
        if (uri.HostNameType != UriHostNameType.Dns ||
            !uri.Host.Contains('.') ||
            uri.IsLoopback)
        {
            return false;
        }

        normalized = uri.AbsoluteUri;

        return normalized.Length <=
            RecipeReferenceRules.MaxUrlLength;
    }

    private async Task ValidateReferencesAsync(
        List<AdminRecipeReferenceRequest>? requested,
        int? currentRecipeId,
        Dictionary<string, List<string>> errors,
        CancellationToken ct)
    {
        // An omitted collection preserves existing references.
        if (requested is null || requested.Count == 0)
            return;

        if (requested.Count >
            RecipeReferenceRules.MaxReferences)
        {
            AddError(errors, "References", "too_many");
            return;
        }

        var recipeIds = new HashSet<int>();
        var articleIds = new HashSet<int>();

        var externalUrls = new HashSet<string>(
            StringComparer.Ordinal);

        for (var index = 0;
             index < requested.Count;
             index++)
        {
            var item = requested[index];
            var key = $"References[{index}]";

            if (item is null)
            {
                AddError(errors, key, "invalid");
                continue;
            }

            // ---------- Internal blog article ----------

            if (item.ArticleId is int articleId)
            {
                if (articleId <= 0)
                {
                    AddError(errors, key, "invalid_article");
                    continue;
                }

                // An internal article must be identified only
                // by its stable article ID.
                if (item.RecipeId.HasValue ||
                    !string.IsNullOrWhiteSpace(item.Url) ||
                    !string.IsNullOrWhiteSpace(item.Title) ||
                    item.DurationMinutes.HasValue)
                {
                    AddError(errors, key, "mixed_type");
                    continue;
                }

                if (!articleIds.Add(articleId))
                {
                    AddError(errors, key, "duplicate_article");
                }

                continue;
            }

            // ---------- Internal recipe ----------

            if (item.RecipeId.HasValue)
            {
                var recipeId = item.RecipeId.Value;

                if (recipeId <= 0)
                {
                    AddError(
                        errors,
                        key,
                        "invalid_recipe");

                    continue;
                }

                // Internal information must come from the
                // referenced recipe, never from browser text.
                if (!string.IsNullOrWhiteSpace(item.Url) ||
                    !string.IsNullOrWhiteSpace(item.Title) ||
                    item.DurationMinutes.HasValue)
                {
                    AddError(errors, key, "mixed_type");
                    continue;
                }

                if (currentRecipeId.HasValue &&
                    currentRecipeId.Value == recipeId)
                {
                    AddError(
                        errors,
                        key,
                        "self_reference");

                    continue;
                }

                if (!recipeIds.Add(recipeId))
                {
                    AddError(
                        errors,
                        key,
                        "duplicate_recipe");
                }

                continue;
            }

            // ---------- External resource ----------

            CheckText(
                errors,
                $"{key}.Title",
                item.Title,
                RecipeReferenceRules.MaxTitleLength,
                required: true);

            if (!TryNormalizeReferenceUrl(
                    item.Url,
                    out var normalizedUrl))
            {
                AddError(
                    errors,
                    $"{key}.Url",
                    "invalid_url");
            }
            else if (!externalUrls.Add(normalizedUrl))
            {
                AddError(
                    errors,
                    $"{key}.Url",
                    "duplicate_url");
            }

            if (!item.DurationMinutes.HasValue)
            {
                AddError(
                    errors,
                    $"{key}.DurationMinutes",
                    "required");
            }
            else
            {
                CheckRange(
                    errors,
                    $"{key}.DurationMinutes",
                    item.DurationMinutes.Value,
                    RecipeReferenceRules.MinDurationMinutes,
                    RecipeReferenceRules.MaxDurationMinutes);
            }
        }

        if (articleIds.Count > 0)
        {
            // Draft articles may be selected by administrators.
            // Public retrieval enforces publication visibility.
            var existingArticleIds =
                await blog.GetExistingArticleIdsAsync(
                    articleIds,
                    publishedOnly: false,
                    ct: ct);

            var existingArticles =
                existingArticleIds.ToHashSet();

            for (var index = 0;
                 index < requested.Count;
                 index++)
            {
                if (requested[index]?.ArticleId is int articleId &&
                    articleIds.Contains(articleId) &&
                    !existingArticles.Contains(articleId))
                {
                    AddError(
                        errors,
                        $"References[{index}]",
                        "article_not_found");
                }
            }
        }

        if (recipeIds.Count == 0)
            return;

        // Draft recipes may be selected in administration.
        // Public retrieval will filter out unpublished targets.
        var existingIds =
            await recipes.GetExistingRecipeIdsAsync(
                recipeIds,
                ct);

        var existing = existingIds.ToHashSet();

        for (var index = 0;
             index < requested.Count;
             index++)
        {
            if (requested[index]?.RecipeId is int recipeId &&
                recipeIds.Contains(recipeId) &&
                !existing.Contains(recipeId))
            {
                AddError(
                    errors,
                    $"References[{index}]",
                    "not_found");
            }
        }
    }

    private static void ApplyTags(
        Recipe recipe,
        List<int>? requestedIds)
    {
        // Null means the caller did not modify tag selection.
        if (requestedIds is null)
            return;

        var selected = requestedIds.ToHashSet();

        // Remove only associations that are no longer selected.
        recipe.RecipeTags.RemoveAll(
            association => !selected.Contains(association.TagId));

        var retained = recipe.RecipeTags
            .Select(association => association.TagId)
            .ToHashSet();

        // Keep unchanged composite-key entities tracked.
        // Add only genuinely new associations.
        foreach (var tagId in selected.OrderBy(id => id))
        {
            if (retained.Contains(tagId))
                continue;

            recipe.RecipeTags.Add(new RecipeTag
            {
                Recipe = recipe,
                TagId = tagId
            });
        }
    }

    private static void ApplyReferences(
        Recipe recipe,
        List<AdminRecipeReferenceRequest>? requested)
    {
        if (requested is null)
            return;

        // The entire ordered collection has already
        // been validated before this method is called.

        var internalIds = requested
            .Where(item => item.RecipeId.HasValue)
            .Select(item => item.RecipeId!.Value)
            .ToHashSet();

        // Remove associations only, never referenced recipes.
        recipe.References.RemoveAll(reference =>
            !internalIds.Contains(
                reference.ReferencedRecipeId));

        var retainedInternal =
            recipe.References.ToDictionary(
                reference => reference.ReferencedRecipeId);

        // External references are retained by their slot.
        // Their database IDs are not public identifiers.
        //
        // Reusing an existing slot avoids temporary
        // unique-index conflicts when rows are reordered.

        var selectedArticleIds = requested
            .Where(item => item.ArticleId.HasValue)
            .Select(item => item.ArticleId!.Value)
            .ToHashSet();

        // Remove associations only, never referenced articles.
        recipe.ArticleReferences.RemoveAll(reference =>
            !selectedArticleIds.Contains(
                reference.ReferencedArticleId));

        var retainedArticles =
            recipe.ArticleReferences.ToDictionary(
                reference => reference.ReferencedArticleId);

        var externalSlots = Enumerable
            .Range(0, requested.Count)
            .Where(index =>
                !requested[index].RecipeId.HasValue &&
                !requested[index].ArticleId.HasValue)
            .ToHashSet();

        recipe.ExternalReferences.RemoveAll(reference =>
            !externalSlots.Contains(reference.SortOrder));

        var retainedExternal =
            recipe.ExternalReferences.ToDictionary(
                reference => reference.SortOrder);

        for (var index = 0;
             index < requested.Count;
             index++)
        {
            var item = requested[index];

            if (item.RecipeId is int recipeId)
            {
                if (retainedInternal.TryGetValue(
                        recipeId,
                        out var existingInternal))
                {
                    existingInternal.SortOrder = index;
                }
                else
                {
                    recipe.References.Add(
                        new RecipeReference
                        {
                            Recipe = recipe,
                            ReferencedRecipeId = recipeId,
                            SortOrder = index
                        });
                }

                continue;
            }

            if (item.ArticleId is int articleId)
            {
                if (retainedArticles.TryGetValue(
                        articleId,
                        out var existingArticle))
                {
                    existingArticle.SortOrder = index;
                }
                else
                {
                    recipe.ArticleReferences.Add(
                        new RecipeArticleReference
                        {
                            Recipe = recipe,
                            ReferencedArticleId = articleId,
                            SortOrder = index
                        });
                }

                continue;
            }

            if (!TryNormalizeReferenceUrl(
                    item.Url,
                    out var normalizedUrl))
            {
                throw new InvalidOperationException(
                    "Unvalidated external recipe reference.");
            }

            if (!retainedExternal.TryGetValue(
                    index,
                    out var external))
            {
                external = new RecipeExternalReference
                {
                    Recipe = recipe,
                    SortOrder = index
                };

                recipe.ExternalReferences.Add(external);
            }

            // Reuse the slot instead of changing its sort order.
            external.Url = normalizedUrl;
            external.Title = item.Title!.Trim();
            external.DurationMinutes =
                item.DurationMinutes!.Value;
        }
    }

    private static List<AdminRecipeReferenceRequest>
        ToReferenceRequests(Recipe recipe)
    {
        var internalItems = recipe.References
            .Select(reference => (
                SortOrder: reference.SortOrder,
                Item: new AdminRecipeReferenceRequest
                {
                    RecipeId = reference.ReferencedRecipeId
                }));

        var articleItems = recipe.ArticleReferences
            .Select(reference => (
                SortOrder: reference.SortOrder,
                Item: new AdminRecipeReferenceRequest
                {
                    ArticleId = reference.ReferencedArticleId
                }));

        var externalItems = recipe.ExternalReferences
            .Select(reference => (
                SortOrder: reference.SortOrder,
                Item: new AdminRecipeReferenceRequest
                {
                    Url = reference.Url,
                    Title = reference.Title,
                    DurationMinutes = reference.DurationMinutes
                }));

        return internalItems
            .Concat(externalItems)
            .Concat(articleItems)
            .OrderBy(reference => reference.SortOrder)
            .ThenBy(reference => reference.Item.RecipeId ?? 0)
            .Select(reference => reference.Item)
            .ToList();
    }

    private static AdminRecipeEditResponse ToEditResponse(Recipe r) => new(r.Slug, r.ImagePath, new AdminRecipeSaveRequest
    {
        Title = r.Title,
        ShortDescription = r.ShortDescription,
        Introduction = r.Introduction,
        CategorySlug = r.Category.Slug,
        TagIds = r.RecipeTags
            .Select(association => association.TagId)
            .OrderBy(id => id)
            .ToList(),
        References = ToReferenceRequests(r),
        PrepMinutes = r.PrepTimeMinutes,
        CookMinutes = r.CookTimeMinutes,
        Servings = r.Servings,
        Calories = r.Calories,
        ProteinG = r.ProteinG,
        CarbsG = r.CarbsG,
        FatG = r.FatG,
        FiberG = r.FiberG,
        SugarG = r.SugarG,
        SaltG = r.SaltG,
        SaturatedFatG = r.SaturatedFatG,
        IsPublished = r.IsPublished,
        IsFavorite = r.IsFavorite,
        ImageAlt = r.ImageAlt,
        Ingredients = r.Ingredients
            .OrderBy(i => i.SortOrder)
            .Select(i => new AdminRecipeIngredientRequest
            {
                Name = i.Name,
                Amount = i.Amount,
                Unit = i.Unit,
                Note = i.Note,
                GroupName = i.GroupName
            }).ToList(),
        Steps = r.Steps.OrderBy(s => s.StepNumber).Select(s => s.Instruction).ToList(),
        Tips = r.Tips.OrderBy(t => t.SortOrder).Select(t => t.Text).ToList()
    })
    {
        GalleryVersion = RecipeGalleryResult.Snapshot(r).Version,
        Images = r.Images
            .OrderBy(i => i.SortOrder)
            .ThenBy(i => i.Id)
            .Select(i => new RecipeImageResponse(
                i.Id, i.ImagePath, i.ImageAlt, i.SortOrder))
            .ToList()
    };

    // ---------- Slug ----------

    // Made once when the recipe is created and never changed afterwards, so links stay stable.
    private async Task<string> MakeUniqueSlugAsync(string title, CancellationToken ct)
    {
        var baseSlug = MakeSlug(title);
        var existing = (await recipes.GetSlugsStartingWithAsync(baseSlug, ct)).ToHashSet();

        if (!existing.Contains(baseSlug)) return baseSlug;

        for (var number = 2; ; number++)
        {
            var candidate = $"{baseSlug}-{number}";
            if (!existing.Contains(candidate)) return candidate;
        }
    }

    private static string MakeSlug(string title)
    {
        var text = title.Trim().ToLowerInvariant()
            .Replace("æ", "ae").Replace("ø", "oe").Replace("å", "aa");

        var builder = new StringBuilder();
        foreach (var c in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue; // é becomes e
            builder.Append((c is (>= 'a' and <= 'z') or (>= '0' and <= '9')) ? c : '-');
        }

        var slug = Regex.Replace(builder.ToString(), "-{2,}", "-").Trim('-');
        if (slug.Length > MaxSlugLength) slug = slug[..MaxSlugLength].Trim('-');
        if (slug.Length == 0) slug = "opskrift";
        if (ReservedSlugs.Contains(slug)) slug += "-opskrift";

        return slug;
    }

    public Task<IReadOnlyList<AdminRecipeReferenceOption>>
        SearchReferenceRecipesAsync(
            string? search,
            string? excludeSlug,
            IReadOnlyCollection<int> selectedIds,
            CancellationToken ct) =>
        recipes.SearchReferenceRecipesAsync(
            search,
            excludeSlug,
            selectedIds,
            ct);

    public Task<IReadOnlyList<AdminCategoryResponse>> GetCategoriesAsync(CancellationToken ct) =>
        recipes.GetCategoriesAsync(ct);
    
    
    public async Task<AdminRecipeEditResponse?> GetAsync(string slug, CancellationToken ct)
    {
        var recipe = await recipes.GetBySlugAsync(slug, ct);
        return recipe is null ? null : ToEditResponse(recipe);
    }

    // The same rules as when creating. The slug and the created date never change.
    public async Task<AdminRecipeSaveResult?> UpdateAsync(
        Guid adminId, string slug, AdminRecipeSaveRequest request, CancellationToken ct)
    {
        var recipe = await recipes.GetBySlugForUpdateAsync(slug, ct);
        if (recipe is null) return null;

        var errors = Validate(request);



        var categoryId = await recipes.GetCategoryIdBySlugAsync(request.CategorySlug?.Trim() ?? "", ct);
        if (categoryId is null) AddError(errors, "CategorySlug", "not_found");

        await ValidateTagsAsync(request.TagIds, errors, ct);

        await ValidateReferencesAsync(
            request.References,
            recipe.Id,
            errors,
            ct);

        if (errors.Count > 0 || categoryId is null) return Failed(errors);

        ApplyTo(recipe, request, categoryId.Value, clock.GetUtcNow().UtcDateTime);
        try
        {
            await recipes.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            AddError(errors, "Recipe", "concurrent_change");
            return Failed(errors);
        }
        catch (DbUpdateException ex)
            when (ex.InnerException is PostgresException pg &&
                  pg.SqlState is "23503" or "23505")
        {
            logger.LogWarning(
                "Recipe save conflict: {SqlState}",
                pg.SqlState);

            AddError(errors, "Recipe", "concurrent_change");
            return Failed(errors);
        }

        Forget(recipe.Slug);
        logger.LogInformation("Admin {UserId} updated recipe {RecipeId}", adminId, recipe.Id);
        return new AdminRecipeSaveResult(
            new AdminRecipeSaveResponse(recipe.Id, recipe.Slug),
            new Dictionary<string, string[]>());
    }

    public async Task<bool> DeleteAsync(Guid adminId, string slug, CancellationToken ct)
    {
        var recipe = await recipes.GetBySlugForUpdateAsync(slug, ct);
        if (recipe is null) return false;

        return await DeleteLoadedRecipeAsync(
            adminId, recipe, ct);
    }

    public async Task<string> DeleteUnpublishedDraftAsync(
        Guid adminId,
        int recipeId,
        string slug,
        DateTime expectedUpdatedAt,
        CancellationToken ct)
    {
        if (adminId == Guid.Empty)
            return "denied";

        if (recipeId <= 0 ||
            string.IsNullOrWhiteSpace(slug) ||
            slug.Length > MaxSlugLength ||
            slug.Any(char.IsControl) ||
            expectedUpdatedAt.Kind != DateTimeKind.Utc ||
            expectedUpdatedAt == default)
        {
            return "invalid";
        }

        try
        {
            var recipe =
                await recipes.GetBySlugForUpdateAsync(
                    slug, ct);

            if (recipe is null ||
                recipe.Id != recipeId)
            {
                return "not_found";
            }

            if (recipe.IsPublished)
                return "already_published";

            if (recipe.UpdatedAt != expectedUpdatedAt)
                return "draft_changed";

            // The repository reuses this tracked recipe.
            // EF Core therefore retains the original
            // UpdatedAt concurrency value during deletion.
            var deleted = await DeleteLoadedRecipeAsync(
                adminId, recipe, ct);

            return deleted
                ? "ok"
                : "draft_changed";
        }
        catch (DbUpdateConcurrencyException)
        {
            return "draft_changed";
        }
    }

    private async Task<bool> DeleteLoadedRecipeAsync(
        Guid adminId,
        Recipe recipe,
        CancellationToken ct)
    {
        var slug = recipe.Slug;

        var paths = recipe.Images.Select(i => i.ImagePath).ToHashSet();
        if (recipe.ImagePath is not null) paths.Add(recipe.ImagePath);

        // Capture retained source references before
        // the recipe and its gallery rows are deleted.
        var sourceIds = recipe.Images
            .Where(i =>
                i.SourceImageId.HasValue &&
                i.SourceImageId.Value != Guid.Empty)
            .Select(i => i.SourceImageId!.Value)
            .ToHashSet();

        var deleted = await recipes.DeleteBySlugAsync(slug, ct) > 0;
        if (deleted)
        {
            // Invalidate cached recipe data immediately
            // after the successful database deletion.
            Forget(slug);

            foreach (var path in paths)
                media.DeleteRecipeImage(path);

            foreach (var sourceId in sourceIds)
                media.DeleteSourceImage(sourceId);
            logger.LogInformation("Admin {UserId} deleted recipe {Slug}", adminId, slug);
        }

        return deleted;
    }

    private void Forget(string slug) => cache.ForgetRecipe(slug);
}
