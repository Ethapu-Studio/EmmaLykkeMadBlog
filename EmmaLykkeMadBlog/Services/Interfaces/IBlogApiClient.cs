using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Services.Interfaces;

public interface IBlogApiClient
{
    Task<ApiResponse<BlogArticleListResponse>>
        GetArticlesAsync(
            string? category,
            string? search,
            int page,
            int pageSize,
            CancellationToken ct);

    Task<ApiResponse<BlogArticleDetailResponse>>
        GetDetailAsync(
            string slug,
            CancellationToken ct);

    Task<ApiResponse<IReadOnlyList<BlogCategoryResponse>>>
        GetCategoriesAsync(CancellationToken ct);
}
