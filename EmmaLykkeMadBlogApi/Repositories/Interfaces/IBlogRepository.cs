using EmmaLykkeMadBlog.Infrastructure.Models;
using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Repositories.Interfaces;

public interface IBlogRepository
{
    // Administration queries.

    Task<int> CountArticlesAsync(
        CancellationToken ct);

    Task<IReadOnlyList<AdminBlogArticleSummary>>
        GetArticlesAsync(
            int skip, int take,
            CancellationToken ct);

    Task<BlogArticle?> GetArticleForUpdateAsync(
        int articleId,
        CancellationToken ct);

    Task<BlogArticleRevision?> GetRevisionAsync(
        int articleId,
        BlogRevisionState state,
        CancellationToken ct);

    Task<BlogArticleRevision?> GetRevisionForUpdateAsync(
        int articleId,
        BlogRevisionState state,
        CancellationToken ct);

    Task<List<BlogArticle>> GetFeaturedArticlesForUpdateAsync(
        CancellationToken ct);

    Task<BlogArticleRevision?> GetRevisionMetadataForUpdateAsync(
        int articleId,
        BlogRevisionState state,
        CancellationToken ct);

    Task<bool> SlugExistsAsync(
        string slug,
        CancellationToken ct);

    // Categories.

    Task<IReadOnlyList<AdminBlogCategoryResponse>>
        GetAdminCategoriesAsync(CancellationToken ct);

    Task<List<BlogCategory>>
        GetCategoriesForUpdateAsync(CancellationToken ct);

    Task<bool> CategoryExistsAsync(
        int categoryId,
        CancellationToken ct);

    Task<bool> CategoryInUseAsync(
        int categoryId,
        CancellationToken ct);

    // Reference and source validation.

    Task<IReadOnlyList<int>> GetExistingArticleIdsAsync(
        IReadOnlyCollection<int> ids,
        bool publishedOnly,
        CancellationToken ct);

    Task<IReadOnlyList<int>> GetExistingRecipeIdsAsync(
        IReadOnlyCollection<int> ids,
        bool publishedOnly,
        CancellationToken ct);

    Task<IReadOnlyList<BlogImageSource>> GetImageSourcesAsync(
        IReadOnlyCollection<Guid> ids,
        CancellationToken ct);

    Task<bool> ImageSourceInUseAsync(
        Guid sourceId,
        CancellationToken ct);

    // Public queries. Published revisions only.

    Task<int> CountPublishedArticlesAsync(
        string? categorySlug,
        string? search,
        CancellationToken ct);

    Task<IReadOnlyList<BlogArticleCardResponse>>
        GetPublishedArticlesAsync(
            string? categorySlug,
            string? search,
            int skip,
            int take,
            CancellationToken ct);

    Task<BlogArticleCardResponse?> GetFeaturedArticleAsync(
        CancellationToken ct);

    Task<BlogArticleRevision?> GetPublishedRevisionAsync(
        string slug,
        CancellationToken ct);

    Task<IReadOnlyList<BlogCategoryResponse>>
        GetPublicCategoriesAsync(CancellationToken ct);

    // Batched, published-only reference summaries.

    Task<IReadOnlyDictionary<int, RecipeReferenceResponse>>
        GetPublicRecipeReferencesAsync(
            IReadOnlyCollection<int> ids,
            CancellationToken ct);

    Task<IReadOnlyDictionary<int, RecipeReferenceResponse>>
        GetPublicArticleReferencesAsync(
            IReadOnlyCollection<int> ids,
            CancellationToken ct);

    // Persistence.

    void AddArticle(BlogArticle article);
    void AddRevision(BlogArticleRevision revision);
    void AddCategory(BlogCategory category);
    void AddImageSource(BlogImageSource source);

    void RemoveArticle(BlogArticle article);
    void RemoveRevision(BlogArticleRevision revision);
    void RemoveCategory(BlogCategory category);
    void RemoveImageSource(BlogImageSource source);

    Task ClearRevisionContentAsync(
        int revisionId,
        CancellationToken ct);

    Task SaveChangesAsync(CancellationToken ct);

    Task<T> ExecuteAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        CancellationToken ct);

    Task<AdminBlogReferenceSearchResponse>
        SearchArticleReferencesAsync(
            string? search,
            int? excludeArticleId,
            IReadOnlyCollection<int> selectedIds,
            CancellationToken ct);
}
