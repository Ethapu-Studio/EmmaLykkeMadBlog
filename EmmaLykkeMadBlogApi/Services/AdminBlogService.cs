using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Infrastructure.Models;
using EmmaLykkeMadBlog.Repositories.Interfaces;
using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace EmmaLykkeMadBlog.Services;

public sealed partial class AdminBlogService(
    IBlogRepository repository,
    IBlogPublicationMediaService publicationMedia,
    ILogger<AdminBlogService> logger)
    : IAdminBlogService
{
    private const int MaxPageSize = 100;
    private const int MaxPage = 10000;

    // ---------- Administration listings ----------

    public async Task<AdminBlogArticleListResponse>
        GetArticlesAsync(
            int page,
            int pageSize,
            CancellationToken ct)
    {
        page = Math.Clamp(page, 1, MaxPage);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);

        var total = await repository.CountArticlesAsync(ct);

        var totalPages = (int)Math.Ceiling(
            total / (double)pageSize);

        page = Math.Min(page, Math.Max(1, totalPages));

        var items = await repository.GetArticlesAsync(
            (page - 1) * pageSize,
            pageSize,
            ct);

        return new AdminBlogArticleListResponse(
            items,
            total,
            page,
            pageSize,
            totalPages);
    }

    public Task<IReadOnlyList<AdminBlogCategoryResponse>>
        GetCategoriesAsync(CancellationToken ct) =>
        repository.GetAdminCategoriesAsync(ct);

    // ---------- Category administration ----------

    public Task<AdminBlogResult> CreateCategoryAsync(
        Guid adminId,
        string? name,
        CancellationToken ct)
    {
        var normalized = NormalizeName(
            name,
            BlogRules.MaxCategoryNameLength);

        if (normalized is null)
            return Failed("invalid_name");

        return MutateAsync(
            adminId,
            "create_category",
            async token =>
            {
                var categories =
                    await repository.GetCategoriesForUpdateAsync(
                        token);

                if (categories.Any(c =>
                    SameName(c.Name, normalized)))
                {
                    return AdminBlogResult.Fail("duplicate_name");
                }

                for (var i = 0; i < categories.Count; i++)
                    categories[i].SortOrder = i;

                var baseSlug = MakeSlug(
                    normalized,
                    "kategori",
                    BlogRules.MaxCategoryNameLength);

                var taken = categories
                    .Select(c => c.Slug)
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);

                var slug = baseSlug;

                for (var i = 2; taken.Contains(slug); i++)
                {
                    slug = WithSuffix(
                        baseSlug,
                        i,
                        BlogRules.MaxCategoryNameLength);
                }

                repository.AddCategory(new BlogCategory
                {
                    Name = normalized,
                    Slug = slug,
                    SortOrder = categories.Count
                });

                await repository.SaveChangesAsync(token);

                return AdminBlogResult.Ok();
            },
            ct);
    }

    public Task<AdminBlogResult> RenameCategoryAsync(
        Guid adminId,
        int categoryId,
        string? name,
        CancellationToken ct)
    {
        if (categoryId <= 0)
            return Failed("not_found");

        var normalized = NormalizeName(
            name,
            BlogRules.MaxCategoryNameLength);

        if (normalized is null)
            return Failed("invalid_name");

        return MutateAsync(
            adminId,
            "rename_category",
            async token =>
            {
                var categories =
                    await repository.GetCategoriesForUpdateAsync(
                        token);

                var category = categories.FirstOrDefault(
                    c => c.Id == categoryId);

                if (category is null)
                    return AdminBlogResult.Fail("not_found");

                if (categories.Any(c =>
                    c.Id != categoryId &&
                    SameName(c.Name, normalized)))
                {
                    return AdminBlogResult.Fail("duplicate_name");
                }

                // Preserve the existing public category URL.
                category.Name = normalized;

                await repository.SaveChangesAsync(token);

                return AdminBlogResult.Ok();
            },
            ct);
    }

    public Task<AdminBlogResult> DeleteCategoryAsync(
        Guid adminId,
        int categoryId,
        CancellationToken ct)
    {
        if (categoryId <= 0)
            return Failed("not_found");

        return MutateAsync(
            adminId,
            "delete_category",
            async token =>
            {
                var categories =
                    await repository.GetCategoriesForUpdateAsync(
                        token);

                var category = categories.FirstOrDefault(
                    c => c.Id == categoryId);

                if (category is null)
                    return AdminBlogResult.Fail("not_found");

                if (await repository.CategoryInUseAsync(
                    categoryId, token))
                {
                    return AdminBlogResult.Fail("category_in_use");
                }

                repository.RemoveCategory(category);
                categories.Remove(category);

                for (var i = 0; i < categories.Count; i++)
                    categories[i].SortOrder = i;

                await repository.SaveChangesAsync(token);

                return AdminBlogResult.Ok();
            },
            ct);
    }

    public Task<AdminBlogResult> ReorderCategoriesAsync(
        Guid adminId,
        AdminCategoryOrderRequest request,
        CancellationToken ct)
    {
        var ids = request?.CategoryIds?.ToArray();
        var expected = request?.ExpectedCategoryIds?.ToArray();

        if (ids is null ||
            expected is null ||
            ids.Any(id => id <= 0) ||
            expected.Any(id => id <= 0) ||
            ids.Distinct().Count() != ids.Length ||
            expected.Distinct().Count() != expected.Length)
        {
            return Failed("invalid_order");
        }

        return MutateAsync(
            adminId,
            "reorder_categories",
            async token =>
            {
                var categories =
                    await repository.GetCategoriesForUpdateAsync(
                        token);

                var current = categories
                    .Select(c => c.Id)
                    .ToArray();

                if (!current.SequenceEqual(expected))
                    return AdminBlogResult.Fail("order_changed");

                if (ids.Length != current.Length ||
                    !ids.ToHashSet().SetEquals(current))
                {
                    return AdminBlogResult.Fail("invalid_order");
                }

                var byId = categories.ToDictionary(c => c.Id);

                for (var i = 0; i < ids.Length; i++)
                    byId[ids[i]].SortOrder = i;

                await repository.SaveChangesAsync(token);

                return AdminBlogResult.Ok();
            },
            ct);
    }

    // ---------- Article creation ----------

    public Task<AdminBlogResult> CreateArticleAsync(
        Guid adminId,
        AdminBlogCreateRequest request,
        CancellationToken ct)
    {
        if (request is null)
            return Failed("invalid_title");

        var title = "";

        if (!string.IsNullOrWhiteSpace(request.Title))
        {
            var normalized = NormalizeName(
                request.Title,
                BlogRules.MaxTitleLength);

            if (normalized is null)
                return Failed("invalid_title");

            title = normalized;
        }

        return MutateAsync(
            adminId,
            "create_article",
            async token =>
            {
                var baseSlug = MakeSlug(
                    title,
                    "nyt-blogindlaeg",
                    BlogRules.MaxTitleLength);

                var slug = baseSlug;

                // Bound collision resolution.
                for (var i = 2; ; i++)
                {
                    if (!await repository.SlugExistsAsync(
                        slug, token))
                    {
                        break;
                    }

                    if (i > 100)
                    {
                        slug = WithUniqueSuffix(
                            baseSlug,
                            BlogRules.MaxTitleLength);

                        if (await repository.SlugExistsAsync(
                            slug, token))
                        {
                            return AdminBlogResult.Fail("conflict");
                        }

                        break;
                    }

                    slug = WithSuffix(
                        baseSlug,
                        i,
                        BlogRules.MaxTitleLength);
                }

                var now = BlogRevisionVersion.Next();

                var article = new BlogArticle
                {
                    Slug = slug,
                    CreatedAt = now,
                    PublishedAt = null,
                    IsFeatured = false
                };

                var draft = new BlogArticleRevision
                {
                    Article = article,
                    State = BlogRevisionState.Draft,
                    Title = title,
                    ShortDescription = "",
                    ReadingMinutes = 0,
                    CreatedAt = now,
                    UpdatedAt = now
                };

                article.Revisions.Add(draft);

                repository.AddArticle(article);

                await repository.SaveChangesAsync(token);

                return AdminBlogResult.Ok(
                    new AdminBlogSaveResponse(
                        article.Id,
                        article.Slug,
                        BlogRevisionVersion.Create(draft),
                        draft.UpdatedAt));
            },
            ct);
    }

    // ---------- Featured article ----------

    public Task<AdminBlogResult> SetFeaturedAsync(
        Guid adminId,
        int articleId,
        bool isFeatured,
        CancellationToken ct)
    {
        if (articleId <= 0)
            return Failed("not_found");

        return MutateAsync(
            adminId,
            "set_featured",
            async token =>
            {
                var article =
                    await repository.GetArticleForUpdateAsync(
                        articleId, token);

                if (article is null)
                    return AdminBlogResult.Fail("not_found");

                if (isFeatured)
                {
                    var published =
                        await repository.GetExistingArticleIdsAsync(
                            new[] { articleId },
                            publishedOnly: true,
                            ct: token);

                    if (published.Count != 1)
                        return AdminBlogResult.Fail("not_published");

                    var featured =
                        await repository
                            .GetFeaturedArticlesForUpdateAsync(token);

                    foreach (var other in featured)
                        other.IsFeatured = false;
                }

                article.IsFeatured = isFeatured;

                await repository.SaveChangesAsync(token);

                return AdminBlogResult.Ok();
            },
            ct);
    }

    // ---------- Transaction and conflict handling ----------

    private async Task<AdminBlogResult> MutateAsync(
        Guid adminId,
        string operation,
        Func<CancellationToken, Task<AdminBlogResult>> action,
        CancellationToken ct)
    {
        if (adminId == Guid.Empty)
            return AdminBlogResult.Fail("denied");

        AdminBlogResult result;

        try
        {
            result = await repository.ExecuteAsync(action, ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return AdminBlogResult.Fail("conflict");
        }
        catch (DbUpdateException ex)
            when (ex.InnerException is PostgresException pg &&
                  IsConflict(pg))
        {
            logger.LogWarning(
                "Blog conflict during {Operation}: {SqlState}",
                operation,
                pg.SqlState);

            return AdminBlogResult.Fail("conflict");
        }
        catch (PostgresException ex) when (IsConflict(ex))
        {
            logger.LogWarning(
                "Blog conflict during {Operation}: {SqlState}",
                operation,
                ex.SqlState);

            return AdminBlogResult.Fail("conflict");
        }

        if (result.Succeeded)
        {
            logger.LogInformation(
                "Admin {UserId} performed blog operation {Operation}",
                adminId,
                operation);
        }

        return result;
    }

    private static bool IsConflict(PostgresException ex) =>
        ex.SqlState is "23505" or "23503" or "40001" or "40P01";

    private static Task<AdminBlogResult> Failed(string code) =>
        Task.FromResult(AdminBlogResult.Fail(code));

    // ---------- Name and slug generation ----------

    private static string? NormalizeName(
        string? value,
        int maximum)
    {
        if (string.IsNullOrWhiteSpace(value) ||
            value.Any(char.IsControl) ||
            value.Length > maximum)
        {
            return null;
        }

        string normalized;

        try
        {
            normalized = Regex.Replace(
                    value.Trim(),
                    @"\s+",
                    " ")
                .Normalize(NormalizationForm.FormC);
        }
        catch (ArgumentException)
        {
            return null;
        }

        return normalized.Length <= maximum &&
               normalized.Any(char.IsLetterOrDigit)
            ? normalized
            : null;
    }

    private static bool SameName(string left, string right) =>
        string.Equals(
            left,
            right,
            StringComparison.OrdinalIgnoreCase);

    private static string MakeSlug(
        string value,
        string fallback,
        int maximum)
    {
        var text = value.ToLowerInvariant()
            .Replace("æ", "ae")
            .Replace("ø", "oe")
            .Replace("å", "aa");

        var builder = new StringBuilder();

        foreach (var character in
            text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) ==
                UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            builder.Append(
                character is
                    (>= 'a' and <= 'z') or
                    (>= '0' and <= '9')
                    ? character
                    : '-');
        }

        var slug = Regex.Replace(
                builder.ToString(),
                "-{2,}",
                "-")
            .Trim('-');

        if (slug.Length > maximum)
            slug = slug[..maximum].Trim('-');

        return slug.Length == 0 ? fallback : slug;
    }

    private static string WithSuffix(
        string slug,
        int number,
        int maximum) =>
        AppendSuffix(
            slug,
            "-" + number.ToString(
                CultureInfo.InvariantCulture),
            maximum);

    private static string WithUniqueSuffix(
        string slug,
        int maximum) =>
        AppendSuffix(
            slug,
            "-" + Guid.NewGuid().ToString("N"),
            maximum);

    private static string AppendSuffix(
        string slug,
        string suffix,
        int maximum)
    {
        var allowed = maximum - suffix.Length;

        var prefix = slug.Length > allowed
            ? slug[..allowed].TrimEnd('-')
            : slug;

        return prefix + suffix;
    }
}
