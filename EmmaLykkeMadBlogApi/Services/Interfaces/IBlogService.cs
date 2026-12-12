using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Services.Interfaces;

public interface IBlogService
{
    Task<BlogArticleListResponse> GetArticlesAsync(
        string? categorySlug,
        string? search,
        int page,
        int pageSize,
        CancellationToken ct);

    Task<BlogArticleDetailResponse?> GetDetailAsync(
        string slug,
        CancellationToken ct);

    Task<IReadOnlyList<BlogCategoryResponse>>
        GetCategoriesAsync(CancellationToken ct);
}
