using System.Data;
using System.Linq.Expressions;
using EmmaLykkeMadBlog.Infrastructure;
using EmmaLykkeMadBlog.Infrastructure.Models;
using EmmaLykkeMadBlog.Repositories.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;
using Microsoft.EntityFrameworkCore;

namespace EmmaLykkeMadBlog.Repositories;

public sealed class BlogRepository(
    EmmaLykkeMadDbContext db) : IBlogRepository
{
    private const int MaxPageSize = 100;

    // ---------- Administration ----------

    public Task<int> CountArticlesAsync(
        CancellationToken ct) =>
        db.BlogArticle.CountAsync(a => a.Revisions.Any(), ct);

    public async Task<IReadOnlyList<AdminBlogArticleSummary>>
        GetArticlesAsync(
            int skip,
            int take,
            CancellationToken ct)
    {
        ValidatePaging(skip, take);

        return await db.BlogArticle
            .AsNoTracking()
            .Where(a => a.Revisions.Any())
            .OrderByDescending(a =>
                a.Revisions.Max(r => r.UpdatedAt))
            .ThenByDescending(a => a.Id)
            .Skip(skip)
            .Take(take)
            .Select(a => new AdminBlogArticleSummary(
                a.Id,
                a.Slug,
                a.Revisions
                    .OrderBy(r => r.State)
                    .Select(r => r.Title)
                    .First(),
                a.Revisions.Any(r =>
                    r.State == BlogRevisionState.Published),
                a.Revisions.Any(r =>
                    r.State == BlogRevisionState.Draft),
                a.IsFeatured,
                a.Revisions.Max(r => r.UpdatedAt),
                a.PublishedAt))
            .ToListAsync(ct);
    }

    public Task<BlogArticle?> GetArticleForUpdateAsync(
        int articleId,
        CancellationToken ct) =>
        db.BlogArticle.SingleOrDefaultAsync(
            a => a.Id == articleId, ct);

    public Task<BlogArticleRevision?> GetRevisionAsync(
        int articleId,
        BlogRevisionState state,
        CancellationToken ct) =>
        WithContent(
            db.BlogArticleRevision
                .AsNoTrackingWithIdentityResolution())
            .SingleOrDefaultAsync(r =>
                r.ArticleId == articleId &&
                r.State == state, ct);

    public Task<BlogArticleRevision?> GetRevisionForUpdateAsync(
        int articleId,
        BlogRevisionState state,
        CancellationToken ct) =>
        WithContent(db.BlogArticleRevision)
            .SingleOrDefaultAsync(r =>
                r.ArticleId == articleId &&
                r.State == state, ct);

    public Task<List<BlogArticle>> GetFeaturedArticlesForUpdateAsync(
        CancellationToken ct) =>
        db.BlogArticle
            .Where(a => a.IsFeatured)
            .ToListAsync(ct);

    // Load metadata without tracking content collections.
    // Used for transactional draft replacement.
    public Task<BlogArticleRevision?> GetRevisionMetadataForUpdateAsync(
        int articleId,
        BlogRevisionState state,
        CancellationToken ct) =>
        db.BlogArticleRevision.SingleOrDefaultAsync(r =>
            r.ArticleId == articleId &&
            r.State == state, ct);

    public Task<bool> SlugExistsAsync(
        string slug,
        CancellationToken ct) =>
        db.BlogArticle.AnyAsync(
            a => a.Slug == slug, ct);

    // ---------- Categories ----------

    public async Task<IReadOnlyList<AdminBlogCategoryResponse>>
        GetAdminCategoriesAsync(CancellationToken ct) =>
        await db.BlogCategory
            .AsNoTracking()
            .OrderBy(c => c.SortOrder)
            .ThenBy(c => c.Name)
            .ThenBy(c => c.Id)
            .Select(c => new AdminBlogCategoryResponse(
                c.Id,
                c.Name,
                c.Slug,
                c.SortOrder,
                db.BlogArticleRevision
                    .Where(r => r.CategoryId == c.Id)
                    .Select(r => r.ArticleId)
                    .Distinct()
                    .Count(),
                db.BlogArticleRevision.Count(r =>
                    r.CategoryId == c.Id &&
                    r.State == BlogRevisionState.Published &&
                    r.Article.PublishedAt != null)))
            .ToListAsync(ct);

    public Task<List<BlogCategory>>
        GetCategoriesForUpdateAsync(CancellationToken ct) =>
        db.BlogCategory
            .OrderBy(c => c.SortOrder)
            .ThenBy(c => c.Name)
            .ThenBy(c => c.Id)
            .ToListAsync(ct);

    public Task<bool> CategoryExistsAsync(
        int categoryId,
        CancellationToken ct) =>
        db.BlogCategory.AnyAsync(
            c => c.Id == categoryId, ct);

    public Task<bool> CategoryInUseAsync(
        int categoryId,
        CancellationToken ct) =>
        db.BlogArticleRevision.AnyAsync(
            r => r.CategoryId == categoryId, ct);

    // ---------- References and image sources ----------

    public async Task<IReadOnlyList<int>>
        GetExistingArticleIdsAsync(
            IReadOnlyCollection<int> ids,
            bool publishedOnly,
            CancellationToken ct)
    {
        if (ids.Count == 0)
            return Array.Empty<int>();

        var keys = ids.Distinct().ToArray();

        var query = db.BlogArticle
            .AsNoTracking()
            .Where(a => keys.Contains(a.Id));

        if (publishedOnly)
        {
            query = query.Where(a =>
                a.PublishedAt != null &&
                a.Revisions.Any(r =>
                    r.State == BlogRevisionState.Published));
        }

        return await query
            .Select(a => a.Id)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<int>>
        GetExistingRecipeIdsAsync(
            IReadOnlyCollection<int> ids,
            bool publishedOnly,
            CancellationToken ct)
    {
        if (ids.Count == 0)
            return Array.Empty<int>();

        var keys = ids.Distinct().ToArray();

        var query = db.Recipe
            .AsNoTracking()
            .Where(r => keys.Contains(r.Id));

        if (publishedOnly)
            query = query.Where(r => r.IsPublished);

        return await query
            .Select(r => r.Id)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<BlogImageSource>>
        GetImageSourcesAsync(
            IReadOnlyCollection<Guid> ids,
            CancellationToken ct)
    {
        if (ids.Count == 0)
            return Array.Empty<BlogImageSource>();

        var keys = ids.Distinct().ToArray();

        return await db.BlogImageSource
            .AsNoTracking()
            .Where(s => keys.Contains(s.Id))
            .ToListAsync(ct);
    }

    public Task<bool> ImageSourceInUseAsync(
        Guid sourceId,
        CancellationToken ct) =>
        db.BlogImage.AnyAsync(
            i => i.SourceImageId == sourceId, ct);

    // ---------- Public queries ----------

    private IQueryable<BlogArticleRevision> Published() =>
        db.BlogArticleRevision
            .AsNoTracking()
            .Where(r =>
                r.State == BlogRevisionState.Published &&
                r.Article.PublishedAt != null);

    private IQueryable<BlogArticleRevision> PublishedFiltered(
        string? categorySlug,
        string? search)
    {
        var query = Published();

        if (!string.IsNullOrWhiteSpace(categorySlug))
        {
            query = query.Where(r =>
                r.Category != null &&
                r.Category.Slug == categorySlug);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            // Escape PostgreSQL LIKE wildcards.
            var escaped = search.Trim()
                .Replace("\\", "\\\\")
                .Replace("%", "\\%")
                .Replace("_", "\\_");

            var pattern = "%" + escaped + "%";

            query = query.Where(r =>
                EF.Functions.ILike(r.Title, pattern, "\\") ||
                EF.Functions.ILike(
                    r.ShortDescription, pattern, "\\"));
        }

        return query;
    }

    private static readonly Expression<
        Func<BlogArticleRevision, BlogArticleCardResponse>>
        CardProjection = r => new BlogArticleCardResponse(
            r.ArticleId,
            r.Article.Slug,
            r.Title,
            r.ShortDescription,
            r.Category != null ? r.Category.Name : null,
            r.Category != null ? r.Category.Slug : null,
            r.ReadingMinutes,
            r.Article.PublishedAt!.Value,
            r.UpdatedAt,
            r.Images
                .Where(i =>
                    i.BlockId == null &&
                    i.ImagePath != null)
                .Select(i => new BlogImageResponse(
                    i.ImagePath!,
                    i.ImageAlt,
                    i.Caption,
                    i.Format))
                .FirstOrDefault());

    public Task<int> CountPublishedArticlesAsync(
        string? categorySlug,
        string? search,
        CancellationToken ct) =>
        PublishedFiltered(categorySlug, search)
            .CountAsync(ct);

    public async Task<IReadOnlyList<BlogArticleCardResponse>>
        GetPublishedArticlesAsync(
            string? categorySlug,
            string? search,
            int skip,
            int take,
            CancellationToken ct)
    {
        ValidatePaging(skip, take);

        return await PublishedFiltered(categorySlug, search)
            .OrderByDescending(r => r.Article.PublishedAt)
            .ThenByDescending(r => r.ArticleId)
            .Skip(skip)
            .Take(take)
            .Select(CardProjection)
            .ToListAsync(ct);
    }

    public Task<BlogArticleCardResponse?>
        GetFeaturedArticleAsync(CancellationToken ct) =>
        Published()
            .OrderByDescending(r => r.Article.IsFeatured)
            .ThenByDescending(r => r.Article.PublishedAt)
            .ThenByDescending(r => r.ArticleId)
            .Select(CardProjection)
            .FirstOrDefaultAsync(ct);

    public Task<BlogArticleRevision?>
        GetPublishedRevisionAsync(
            string slug,
            CancellationToken ct) =>
        WithContent(
            Published().AsNoTrackingWithIdentityResolution())
            .SingleOrDefaultAsync(
                r => r.Article.Slug == slug, ct);

    public async Task<IReadOnlyList<BlogCategoryResponse>>
        GetPublicCategoriesAsync(CancellationToken ct) =>
        await db.BlogCategory
            .AsNoTracking()
            .OrderBy(c => c.SortOrder)
            .ThenBy(c => c.Name)
            .ThenBy(c => c.Id)
            .Where(c => db.BlogArticleRevision.Any(r =>
                r.CategoryId == c.Id &&
                r.State == BlogRevisionState.Published &&
                r.Article.PublishedAt != null))
            .Select(c => new BlogCategoryResponse(
                c.Id,
                c.Name,
                c.Slug,
                c.SortOrder,
                db.BlogArticleRevision.Count(r =>
                    r.CategoryId == c.Id &&
                    r.State == BlogRevisionState.Published &&
                    r.Article.PublishedAt != null)))
            .ToListAsync(ct);

    // Load only the requested revision.
    // Reference targets are resolved separately as summaries.
    private static IQueryable<BlogArticleRevision> WithContent(
        IQueryable<BlogArticleRevision> query) =>
        query
            .Include(r => r.Article)
            .Include(r => r.Category)
            .Include(r => r.Blocks.OrderBy(b => b.SortOrder))
                .ThenInclude(b =>
                    b.Images.OrderBy(i => i.SortOrder))
            .Include(r => r.Images.Where(i => i.BlockId == null))
            .AsSingleQuery();

    // ---------- Administration reference selection ----------

    public async Task<AdminBlogReferenceSearchResponse>
        SearchArticleReferencesAsync(
            string? search,
            int? excludeArticleId,
            IReadOnlyCollection<int> selectedIds,
            CancellationToken ct)
    {
        if (!BlogReferenceSearchRules.IsValid(
            BlogReferenceSearchRules.Article,
            search,
            excludeArticleId,
            selectedIds))
        {
            throw new ArgumentException(
                "Invalid article reference search.");
        }

        var ids = selectedIds.Distinct().ToArray();

        // One eligible revision per article.
        // Prefer published content over unpublished
        // changes to an already published article.
        var query = db.BlogArticleRevision
            .AsNoTracking()
            .Where(r =>
                (
                    r.State == BlogRevisionState.Published &&
                    r.Article.PublishedAt != null
                ) ||
                (
                    r.State == BlogRevisionState.Draft &&
                    !r.Article.Revisions.Any(p =>
                        p.State == BlogRevisionState.Published &&
                        p.Article.PublishedAt != null)
                ));

        if (excludeArticleId.HasValue)
        {
            var excluded = excludeArticleId.Value;

            query = query.Where(r =>
                r.ArticleId != excluded);
        }

        var selectedQuery = query.Where(r =>
            ids.Contains(r.ArticleId));

        var matchesQuery = query.Where(r =>
            !ids.Contains(r.ArticleId));

        if (!string.IsNullOrWhiteSpace(search))
        {
            var escaped = search.Trim()
                .Replace("\\", "\\\\")
                .Replace("%", "\\%")
                .Replace("_", "\\_");

            var pattern = "%" + escaped + "%";

            matchesQuery = matchesQuery.Where(r =>
                EF.Functions.ILike(
                    r.Title,
                    pattern,
                    "\\"));
        }

        // Resolve selected IDs independently of the
        // search query so existing selections are retained.
        IReadOnlyList<AdminBlogReferenceItem> selected =
            ids.Length == 0
                ? Array.Empty<AdminBlogReferenceItem>()
                : await selectedQuery
                    .OrderBy(r => r.Title)
                    .ThenBy(r => r.ArticleId)
                    .Select(AdminReferenceProjection)
                    .ToListAsync(ct);

        var matches = await matchesQuery
            .OrderBy(r => r.Title)
            .ThenBy(r => r.ArticleId)
            .Take(BlogReferenceSearchRules.MaxResults)
            .Select(AdminReferenceProjection)
            .ToListAsync(ct);

        return new AdminBlogReferenceSearchResponse(
            selected,
            matches);
    }

    private static readonly Expression<
        Func<BlogArticleRevision, AdminBlogReferenceItem>>
        AdminReferenceProjection = r =>
            new AdminBlogReferenceItem(
                r.ArticleId,
                r.Article.Slug,
                r.Title,
                r.ReadingMinutes,

                r.State == BlogRevisionState.Published &&
                r.Article.PublishedAt != null
                    ? r.Images
                        .Where(i =>
                            i.BlockId == null &&
                            i.ImagePath != null)
                        .Select(i => i.ImagePath)
                        .FirstOrDefault()
                    : null,

                r.State == BlogRevisionState.Published &&
                r.Article.PublishedAt != null);

    // ---------- Published reference summaries ----------

    public async Task<
        IReadOnlyDictionary<int, RecipeReferenceResponse>>
        GetPublicRecipeReferencesAsync(
            IReadOnlyCollection<int> ids,
            CancellationToken ct)
    {
        if (ids.Count == 0)
        {
            return new Dictionary<
                int, RecipeReferenceResponse>();
        }

        var keys = ids.Distinct().ToArray();

        var recipes = await db.Recipe
            .AsNoTracking()
            .Where(r =>
                keys.Contains(r.Id) &&
                r.IsPublished)
            .Select(r => new
            {
                r.Id,
                r.Slug,
                r.Title,
                r.ImagePath,
                DurationMinutes =
                    r.PrepTimeMinutes + r.CookTimeMinutes
            })
            .ToListAsync(ct);

        return recipes.ToDictionary(
            r => r.Id,
            r => new RecipeReferenceResponse(
                RecipeReferenceKinds.Recipe,
                r.Title,
                r.DurationMinutes,
                r.Slug,
                r.ImagePath,
                null,
                0));
    }

    public async Task<
        IReadOnlyDictionary<int, RecipeReferenceResponse>>
        GetPublicArticleReferencesAsync(
            IReadOnlyCollection<int> ids,
            CancellationToken ct)
    {
        if (ids.Count == 0)
        {
            return new Dictionary<
                int, RecipeReferenceResponse>();
        }

        var keys = ids.Distinct().ToArray();

        var articles = await Published()
            .Where(r => keys.Contains(r.ArticleId))
            .Select(r => new
            {
                Id = r.ArticleId,
                Slug = r.Article.Slug,
                r.Title,
                r.ReadingMinutes,

                ImagePath = r.Images
                    .Where(i =>
                        i.BlockId == null &&
                        i.ImagePath != null)
                    .Select(i => i.ImagePath)
                    .FirstOrDefault()
            })
            .ToListAsync(ct);

        return articles.ToDictionary(
            a => a.Id,
            a => new RecipeReferenceResponse(
                RecipeReferenceKinds.Article,
                a.Title,
                a.ReadingMinutes,
                a.Slug,
                a.ImagePath,
                null,
                0));
    }

    // ---------- Persistence ----------

    public void AddArticle(BlogArticle article) =>
        db.BlogArticle.Add(article);

    public void AddRevision(BlogArticleRevision revision) =>
        db.BlogArticleRevision.Add(revision);

    public void AddCategory(BlogCategory category) =>
        db.BlogCategory.Add(category);

    public void AddImageSource(BlogImageSource source) =>
        db.BlogImageSource.Add(source);

    public void RemoveArticle(BlogArticle article) =>
        db.BlogArticle.Remove(article);

    public void RemoveRevision(BlogArticleRevision revision) =>
        db.BlogArticleRevision.Remove(revision);

    public void RemoveCategory(BlogCategory category) =>
        db.BlogCategory.Remove(category);

    public void RemoveImageSource(BlogImageSource source) =>
        db.BlogImageSource.Remove(source);

    public async Task ClearRevisionContentAsync(
        int revisionId,
        CancellationToken ct)
    {
        // This is a draft-content replacement operation.
        // Never allow this helper to clear a published revision.

        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException(
                "Content replacement requires a transaction.");
        }

        var isDraft = await db.BlogArticleRevision
            .AnyAsync(r =>
                r.Id == revisionId &&
                r.State == BlogRevisionState.Draft, ct);

        if (!isDraft)
        {
            throw new InvalidOperationException(
                "Only draft content can be cleared.");
        }

        // ExecuteDelete bypasses EF's change tracker.
        // Reject tracked content to prevent stale entity updates.
        if (db.ChangeTracker.Entries<BlogContentBlock>()
                .Any(e => e.Entity.RevisionId == revisionId) ||
            db.ChangeTracker.Entries<BlogImage>()
                .Any(e => e.Entity.RevisionId == revisionId))
        {
            throw new InvalidOperationException(
                "Draft content must not be tracked during replacement.");
        }

        // Remove image placements, never shared originals.
        await db.BlogImage
            .Where(i => i.RevisionId == revisionId)
            .ExecuteDeleteAsync(ct);

        await db.BlogContentBlock
            .Where(b => b.RevisionId == revisionId)
            .ExecuteDeleteAsync(ct);
    }

    public async Task SaveChangesAsync(
        CancellationToken ct) =>
        await db.SaveChangesAsync(ct);

    public async Task<T> ExecuteAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        CancellationToken ct)
    {
        var strategy = db.Database.CreateExecutionStrategy();

        return await strategy.ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();

            await using var transaction =
                await db.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable, ct);

            // Coordinate blog publication and media
            // reconciliation across API processes.
            await db.Database.ExecuteSqlRawAsync(
                "SELECT pg_advisory_xact_lock(1745138291, 80607)",
                ct);

            var result = await operation(ct);

            await transaction.CommitAsync(ct);

            return result;
        });
    }

    private static void ValidatePaging(int skip, int take)
    {
        if (skip < 0)
            throw new ArgumentOutOfRangeException(nameof(skip));

        if (take < 1 || take > MaxPageSize)
            throw new ArgumentOutOfRangeException(nameof(take));
    }
}
