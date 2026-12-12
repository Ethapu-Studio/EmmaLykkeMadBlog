using System.Text.Json;
using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Infrastructure.Models;
using EmmaLykkeMadBlog.Utility.Models;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace EmmaLykkeMadBlog.Services;

public sealed partial class AdminBlogService
{
    private static readonly JsonSerializerOptions BlogJson =
        new(JsonSerializerDefaults.Web);

    // ---------- Retrieve editable content ----------

    public async Task<AdminBlogEditResponse?> GetDraftAsync(
        int articleId,
        CancellationToken ct)
    {
        if (articleId <= 0)
            return null;

        var revision = await repository.GetRevisionAsync(
            articleId,
            BlogRevisionState.Draft,
            ct);

        // A published article without a draft can be edited
        // using a copy of its currently published content.
        revision ??= await repository.GetRevisionAsync(
            articleId,
            BlogRevisionState.Published,
            ct);

        if (revision is null)
            return null;

        var article = revision.Article;

        var draft = MapDraft(revision);

        return new AdminBlogEditResponse(
            article.Id,
            article.Slug,
            article.PublishedAt.HasValue,
            article.IsFeatured,
            article.PublishedAt,
            draft);
    }

    // ---------- Save editable content ----------

    public async Task<AdminBlogDraftResult> SaveDraftAsync(
        Guid adminId,
        int articleId,
        AdminBlogDraftRequest request,
        CancellationToken ct)
    {
        if (adminId == Guid.Empty)
            return AdminBlogDraftResult.Fail("denied");

        if (articleId <= 0)
            return AdminBlogDraftResult.Fail("not_found");

        var errors = BlogContentValidator.Validate(request);

        if (errors.Count != 0)
            return AdminBlogDraftResult.Invalid(errors);

        if (string.IsNullOrWhiteSpace(request.Version))
            return AdminBlogDraftResult.Fail("draft_changed");

        AdminBlogDraftResult result;

        try
        {
            result = await repository.ExecuteAsync(
                async token =>
                {
                    var article =
                        await repository.GetArticleForUpdateAsync(
                            articleId, token);

                    if (article is null)
                    {
                        return AdminBlogDraftResult.Fail(
                            "not_found");
                    }

                    var draft =
                        await repository
                            .GetRevisionMetadataForUpdateAsync(
                                articleId,
                                BlogRevisionState.Draft,
                                token);

                    var baseline = draft;

                    if (baseline is null)
                    {
                        baseline =
                            await repository
                                .GetRevisionMetadataForUpdateAsync(
                                    articleId,
                                    BlogRevisionState.Published,
                                    token);
                    }

                    if (baseline is null ||
                        !BlogRevisionVersion.Matches(
                            baseline, request.Version))
                    {
                        return AdminBlogDraftResult.Fail(
                            "draft_changed");
                    }

                    var referenceErrors =
                        await ValidateDraftReferencesAsync(
                            articleId,
                            request,
                            publishing: false,
                            ct: token);

                    if (referenceErrors.Count != 0)
                    {
                        return AdminBlogDraftResult.Invalid(
                            referenceErrors);
                    }

                    var now = BlogRevisionVersion.Next(
                        baseline.UpdatedAt);

                    var creatingDraft = draft is null;

                    if (creatingDraft)
                    {
                        draft = new BlogArticleRevision
                        {
                            ArticleId = articleId,
                            State = BlogRevisionState.Draft,
                            CreatedAt = now
                        };

                        repository.AddRevision(draft);
                    }

                    var target = draft!;

                    target.Title =
                        request.Title?.Trim() ?? "";

                    target.ShortDescription =
                        request.ShortDescription?.Trim() ?? "";

                    target.CategoryId = request.CategoryId;

                    target.SeoTitle =
                        OptionalText(request.SeoTitle);

                    target.SeoDescription =
                        OptionalText(request.SeoDescription);

                    target.ReadingMinutes =
                        BlogContentValidator
                            .CalculateReadingMinutes(request);

                    target.UpdatedAt = now;

                    // Save metadata first, checking concurrency
                    // before replacing any existing content.
                    await repository.SaveChangesAsync(token);

                    if (!creatingDraft)
                    {
                        await repository.ClearRevisionContentAsync(
                            target.Id, token);
                    }

                    AddDraftContent(target, request);

                    await repository.SaveChangesAsync(token);

                    return AdminBlogDraftResult.Ok(
                        new AdminBlogSaveResponse(
                            article.Id,
                            article.Slug,
                            BlogRevisionVersion.Create(target),
                            target.UpdatedAt));
                },
                ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return AdminBlogDraftResult.Fail("draft_changed");
        }
        catch (DbUpdateException ex)
            when (ex.InnerException is PostgresException pg &&
                  IsConflict(pg))
        {
            logger.LogWarning(
                "Blog draft database conflict: {SqlState}",
                pg.SqlState);

            return AdminBlogDraftResult.Fail("conflict");
        }
        catch (PostgresException ex) when (IsConflict(ex))
        {
            logger.LogWarning(
                "Blog draft database conflict: {SqlState}",
                ex.SqlState);

            return AdminBlogDraftResult.Fail("conflict");
        }

        if (result.Succeeded)
        {
            logger.LogDebug(
                "Admin {UserId} saved blog draft {ArticleId}",
                adminId,
                articleId);
        }

        return result;
    }

    // ---------- Database-backed validation ----------

    private async Task<IReadOnlyDictionary<string, string[]>>
        ValidateDraftReferencesAsync(
            int articleId,
            AdminBlogDraftRequest request,
            bool publishing,
            CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();

        if (request.CategoryId is int categoryId &&
            !await repository.CategoryExistsAsync(
                categoryId, ct))
        {
            errors["CategoryId"] = ["not_found"];
        }

        var recipeIds = request.Blocks
            .Where(b => b.RecipeId.HasValue)
            .Select(b => b.RecipeId!.Value)
            .Distinct()
            .ToArray();

        var articleIds = request.Blocks
            .Where(b => b.ReferencedArticleId.HasValue)
            .Select(b => b.ReferencedArticleId!.Value)
            .Distinct()
            .ToArray();

        var existingRecipes = (
            await repository.GetExistingRecipeIdsAsync(
                recipeIds, publishing, ct))
            .ToHashSet();

        var existingArticles = (
            await repository.GetExistingArticleIdsAsync(
                articleIds, publishing, ct))
            .ToHashSet();

        var images = new List<(
            BlogImageRequest Image,
            string Field)>();

        if (request.CoverImage is not null)
        {
            images.Add((
                request.CoverImage,
                "CoverImage"));
        }

        for (var i = 0; i < request.Blocks.Count; i++)
        {
            var block = request.Blocks[i];
            var field = $"Blocks[{i}]";

            if (block.RecipeId is int recipeId &&
                !existingRecipes.Contains(recipeId))
            {
                errors[field + ".RecipeId"] =
                    [publishing
                        ? "not_published"
                        : "not_found"];
            }

            if (block.ReferencedArticleId is int targetId)
            {
                if (targetId == articleId)
                {
                    errors[field + ".ReferencedArticleId"] =
                        ["self_reference"];
                }
                else if (!existingArticles.Contains(targetId))
                {
                    errors[field + ".ReferencedArticleId"] =
                        [publishing
                            ? "not_published"
                            : "not_found"];
                }
            }

            for (var j = 0; j < block.Images.Count; j++)
            {
                images.Add((
                    block.Images[j],
                    $"{field}.Images[{j}]"));
            }
        }

        var sourceIds = images
            .Select(i => i.Image.SourceImageId)
            .Distinct()
            .ToArray();

        var sources = (
            await repository.GetImageSourcesAsync(
                sourceIds, ct))
            .ToDictionary(s => s.Id);

        foreach (var (image, field) in images)
        {
            if (!sources.TryGetValue(
                image.SourceImageId, out var source))
            {
                errors[field + ".SourceImageId"] =
                    ["not_found"];

                continue;
            }

            var (width, height) =
                BlogImageSpec.GetDimensions(image.Format);

            if (!image.Crop.FitsSource(
                source.Width,
                source.Height,
                width,
                height))
            {
                errors[field + ".Crop"] =
                    ["invalid_crop"];
            }
        }

        return errors;
    }

    // ---------- Convert request to database content ----------

    private static void AddDraftContent(
        BlogArticleRevision revision,
        AdminBlogDraftRequest request)
    {
        if (request.CoverImage is not null)
        {
            revision.Images.Add(
                CreateDraftImage(
                    revision,
                    request.CoverImage,
                    0));
        }

        for (var i = 0; i < request.Blocks.Count; i++)
        {
            var item = request.Blocks[i];

            var block = new BlogContentBlock
            {
                Revision = revision,
                SortOrder = i,
                BlockType = item.Type,
                RecipeId = item.RecipeId,
                ReferencedArticleId =
                    item.ReferencedArticleId,

                ContentJson = JsonSerializer.Serialize(
                    item.Content, BlogJson)
            };

            revision.Blocks.Add(block);

            for (var j = 0; j < item.Images.Count; j++)
            {
                var image = CreateDraftImage(
                    revision,
                    item.Images[j],
                    j);

                image.Block = block;

                block.Images.Add(image);
                revision.Images.Add(image);
            }
        }
    }

    private static BlogImage CreateDraftImage(
        BlogArticleRevision revision,
        BlogImageRequest image,
        int sortOrder) =>
        new()
        {
            Revision = revision,
            SourceImageId = image.SourceImageId,
            Format = image.Format,
            SortOrder = sortOrder,
            ImageAlt = image.ImageAlt?.Trim() ?? "",
            Caption = OptionalText(image.Caption),

            // Draft images are never assigned a public path.
            ImagePath = null,

            CropCenterX = image.Crop.CenterX,
            CropCenterY = image.Crop.CenterY,
            CropZoom = image.Crop.Zoom
        };

    // ---------- Convert database content to editor contract ----------

    private static AdminBlogDraftRequest MapDraft(
        BlogArticleRevision revision)
    {
        var cover = revision.Images.SingleOrDefault(
            i => i.BlockId == null);

        return new AdminBlogDraftRequest
        {
            Version = BlogRevisionVersion.Create(revision),
            Title = revision.Title,
            ShortDescription = revision.ShortDescription,
            CategoryId = revision.CategoryId,
            SeoTitle = revision.SeoTitle,
            SeoDescription = revision.SeoDescription,

            CoverImage = cover is null
                ? null
                : MapDraftImage(cover),

            Blocks = revision.Blocks
                .OrderBy(b => b.SortOrder)
                .Select(b => new AdminBlogBlockRequest
                {
                    Type = b.BlockType,

                    Content =
                        JsonSerializer
                            .Deserialize<BlogBlockContent>(
                                b.ContentJson, BlogJson)
                        ?? throw new InvalidOperationException(
                            "Invalid stored blog content."),

                    RecipeId = b.RecipeId,

                    ReferencedArticleId =
                        b.ReferencedArticleId,

                    Images = b.Images
                        .OrderBy(i => i.SortOrder)
                        .Select(MapDraftImage)
                        .ToList()
                })
                .ToList()
        };
    }

    private static BlogImageRequest MapDraftImage(
        BlogImage image) =>
        new()
        {
            SourceImageId = image.SourceImageId,
            Format = image.Format,
            ImageAlt = image.ImageAlt,
            Caption = image.Caption,

            Crop = new ImageCrop(
                image.CropCenterX,
                image.CropCenterY,
                image.CropZoom)
        };

    private static string? OptionalText(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? null
            : value.Trim();
}
