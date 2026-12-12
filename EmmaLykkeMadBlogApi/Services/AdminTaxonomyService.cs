using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Infrastructure.Models;
using EmmaLykkeMadBlog.Repositories.Interfaces;
using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Npgsql;

namespace EmmaLykkeMadBlog.Services;

public sealed class AdminTaxonomyService(
    IAdminTaxonomyRepository repository,
    IMemoryCache cache,
    ILogger<AdminTaxonomyService> logger)
    : IAdminTaxonomyService
{
    private const int MaxNameLength = 100;
    private const int MaxSlugLength = 100;

    private sealed record Change(
        string Code,
        IReadOnlyList<string> RecipeSlugs);

    private static Change Fail(string code) =>
        new(code, []);

    private static Change Ok(
        IReadOnlyList<string>? slugs = null) =>
        new("ok", slugs ?? []);

    public Task<AdminTaxonomyResponse> GetAsync(
        CancellationToken ct) =>
        repository.GetAsync(ct);

    // ---------- Categories ----------

    public Task<AdminTaxonomyResult> CreateCategoryAsync(
        Guid adminId, string? name, CancellationToken ct)
    {
        var normalized = NormalizeName(name);

        if (normalized is null)
            return InvalidName();

        return MutateAsync(adminId, "create_category", async token =>
        {
            var categories =
                await repository.GetCategoriesAsync(token);

            if (IsReservedCategoryName(normalized) ||
                categories.Any(c => SameName(c.Name, normalized)))
                return Fail("duplicate_name");

            // Normalize ordering before appending the new category.
            for (var i = 0; i < categories.Count; i++)
                categories[i].SortOrder = i;

            repository.AddCategory(new Category
            {
                Name = normalized,
                Slug = UniqueSlug(
                    normalized,
                    categories.Select(c => c.Slug)
                        .Append(RecipeCategories.FavoritesSlug),
                    "kategori"),
                SortOrder = categories.Count
            });

            await repository.SaveChangesAsync(token);

            return Ok();
        }, ct);
    }

    public Task<AdminTaxonomyResult> RenameCategoryAsync(
        Guid adminId, int id, string? name, CancellationToken ct)
    {
        var normalized = NormalizeName(name);

        if (normalized is null)
            return InvalidName();

        return MutateAsync(adminId, "rename_category", async token =>
        {
            var categories =
                await repository.GetCategoriesAsync(token);

            var category = categories.FirstOrDefault(c => c.Id == id);

            if (category is null)
                return Fail("not_found");

            if (IsReservedCategoryName(normalized) ||
                categories.Any(c =>
                    c.Id != id && SameName(c.Name, normalized)))
                return Fail("duplicate_name");

            var slugs =
                await repository.GetCategoryRecipeSlugsAsync(id, token);

            // Keep the existing slug so public links remain valid.
            category.Name = normalized;

            await repository.SaveChangesAsync(token);

            return Ok(slugs);
        }, ct);
    }

    public Task<AdminTaxonomyResult> DeleteCategoryAsync(
        Guid adminId, int id, CancellationToken ct) =>
        MutateAsync(adminId, "delete_category", async token =>
        {
            var categories =
                await repository.GetCategoriesAsync(token);

            var category = categories.FirstOrDefault(c => c.Id == id);

            if (category is null)
                return Fail("not_found");

            var slugs =
                await repository.GetCategoryRecipeSlugsAsync(id, token);

            // Published and unpublished recipes both prevent deletion.
            if (slugs.Count != 0)
                return Fail("category_in_use");

            repository.RemoveCategory(category);
            categories.Remove(category);

            for (var i = 0; i < categories.Count; i++)
                categories[i].SortOrder = i;

            await repository.SaveChangesAsync(token);

            return Ok();
        }, ct);

    public Task<AdminTaxonomyResult> ReorderCategoriesAsync(
        Guid adminId,
        AdminCategoryOrderRequest request,
        CancellationToken ct)
    {
        var ids = request.CategoryIds?.ToArray();
        var expected = request.ExpectedCategoryIds?.ToArray();

        if (ids is null || expected is null ||
            ids.Any(id => id <= 0) ||
            ids.Distinct().Count() != ids.Length)
        {
            return Task.FromResult(
                new AdminTaxonomyResult("invalid_order"));
        }

        return MutateAsync(adminId, "reorder_categories", async token =>
        {
            var categories =
                await repository.GetCategoriesAsync(token);

            var current = categories.Select(c => c.Id).ToArray();

            // Reject stale reorder requests from another admin session.
            if (!current.SequenceEqual(expected))
                return Fail("order_changed");

            if (ids.Length != current.Length ||
                !ids.ToHashSet().SetEquals(current))
                return Fail("invalid_order");

            var byId = categories.ToDictionary(c => c.Id);

            for (var i = 0; i < ids.Length; i++)
                byId[ids[i]].SortOrder = i;

            await repository.SaveChangesAsync(token);

            return Ok();
        }, ct);
    }

    // ---------- Tags ----------

    public Task<AdminTaxonomyResult> CreateTagAsync(
        Guid adminId, string? name, CancellationToken ct)
    {
        var normalized = NormalizeName(name);

        if (normalized is null)
            return InvalidName();

        return MutateAsync(adminId, "create_tag", async token =>
        {
            var tags = await repository.GetTagsAsync(token);

            if (tags.Any(t => SameName(t.Name, normalized)))
                return Fail("duplicate_name");

            repository.AddTag(new Tag
            {
                Name = normalized,
                Slug = UniqueSlug(
                    normalized,
                    tags.Select(t => t.Slug),
                    "tag")
            });

            await repository.SaveChangesAsync(token);

            return Ok();
        }, ct);
    }

    public Task<AdminTaxonomyResult> RenameTagAsync(
        Guid adminId, int id, string? name, CancellationToken ct)
    {
        var normalized = NormalizeName(name);

        if (normalized is null)
            return InvalidName();

        return MutateAsync(adminId, "rename_tag", async token =>
        {
            var tags = await repository.GetTagsAsync(token);
            var tag = tags.FirstOrDefault(t => t.Id == id);

            if (tag is null)
                return Fail("not_found");

            if (tags.Any(t =>
                t.Id != id && SameName(t.Name, normalized)))
                return Fail("duplicate_name");

            var slugs =
                await repository.GetTagRecipeSlugsAsync(id, token);

            tag.Name = normalized;

            await repository.SaveChangesAsync(token);

            return Ok(slugs);
        }, ct);
    }

    public Task<AdminTaxonomyResult> DeleteTagAsync(
        Guid adminId, int id, bool confirmed, CancellationToken ct) =>
        MutateAsync(adminId, "delete_tag", async token =>
        {
            var tags = await repository.GetTagsAsync(token);
            var tag = tags.FirstOrDefault(t => t.Id == id);

            if (tag is null)
                return Fail("not_found");

            var slugs =
                await repository.GetTagRecipeSlugsAsync(id, token);

            if (slugs.Count > 0 && !confirmed)
                return Fail("tag_in_use");

            // Remove join records, never the associated recipes.
            await repository.RemoveTagAssociationsAsync(id, token);

            repository.RemoveTag(tag);

            await repository.SaveChangesAsync(token);

            return Ok(slugs);
        }, ct);

    // ---------- Transactions and cache invalidation ----------

    private async Task<AdminTaxonomyResult> MutateAsync(
        Guid adminId,
        string operation,
        Func<CancellationToken, Task<Change>> action,
        CancellationToken ct)
    {
        Change result;

        try
        {
            result = await repository.ExecuteAsync(action, ct);
        }
        catch (DbUpdateException ex)
            when (ex.InnerException is PostgresException pg &&
                  IsConflict(pg))
        {
            logger.LogWarning(
                "Taxonomy conflict during {Operation}: {SqlState}",
                operation, pg.SqlState);

            return new AdminTaxonomyResult("conflict");
        }
        catch (PostgresException ex) when (IsConflict(ex))
        {
            logger.LogWarning(
                "Taxonomy conflict during {Operation}: {SqlState}",
                operation, ex.SqlState);

            return new AdminTaxonomyResult("conflict");
        }

        if (result.Code == "ok")
        {
            // Invalidate only after the transaction commits.
            cache.Remove(RecipeCacheKeys.Home);

            foreach (var slug in result.RecipeSlugs)
                cache.ForgetRecipe(slug);

            logger.LogInformation(
                "Admin {UserId} performed {Operation}",
                adminId, operation);
        }

        return new AdminTaxonomyResult(result.Code);
    }

    private static bool IsConflict(PostgresException ex) =>
        ex.SqlState is "23505" or "23503" or "40001" or "40P01";

    // ---------- Name and slug validation ----------

    private static Task<AdminTaxonomyResult> InvalidName() =>
        Task.FromResult(new AdminTaxonomyResult("invalid_name"));

    private static string? NormalizeName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return null;

        if (name.Any(char.IsControl))
            return null;

        var text = Regex.Replace(name.Trim(), @"\s+", " ")
            .Normalize(NormalizationForm.FormC);

        return text.Length <= MaxNameLength &&
               text.Any(char.IsLetterOrDigit)
            ? text
            : null;
    }

    private static bool IsReservedCategoryName(string name) =>
        SameName(name, RecipeCategories.FavoritesName) ||
        string.Equals(
            UniqueSlug(name, Array.Empty<string>(), "kategori"),
            RecipeCategories.FavoritesSlug,
            StringComparison.OrdinalIgnoreCase);

    private static bool SameName(string left, string right) =>
        string.Equals(
            left.Normalize(NormalizationForm.FormC),
            right.Normalize(NormalizationForm.FormC),
            StringComparison.OrdinalIgnoreCase);

    private static string UniqueSlug(
        string name,
        IEnumerable<string> existing,
        string fallback)
    {
        var text = name.ToLowerInvariant()
            .Replace("æ", "ae")
            .Replace("ø", "oe")
            .Replace("å", "aa");

        var builder = new StringBuilder();

        foreach (var c in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) ==
                UnicodeCategory.NonSpacingMark)
                continue;

            builder.Append(
                c is (>= 'a' and <= 'z') or (>= '0' and <= '9')
                    ? c
                    : '-');
        }

        var slug = Regex.Replace(builder.ToString(), "-{2,}", "-")
            .Trim('-');

        if (slug.Length > MaxSlugLength)
            slug = slug[..MaxSlugLength].Trim('-');

        if (slug.Length == 0)
            slug = fallback;

        var taken = existing.ToHashSet(
            StringComparer.OrdinalIgnoreCase);

        if (!taken.Contains(slug))
            return slug;

        for (var number = 2; ; number++)
        {
            var suffix = "-" + number.ToString(
                CultureInfo.InvariantCulture);

            var maxPrefix = MaxSlugLength - suffix.Length;

            var prefix = slug.Length > maxPrefix
                ? slug[..maxPrefix].TrimEnd('-')
                : slug;

            var candidate = prefix + suffix;

            if (!taken.Contains(candidate))
                return candidate;
        }
    }
}
