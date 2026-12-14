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


    // The caller owns and disposes the response.
    // No browser authentication token is required
    // for currently published media.
    Task<HttpResponseMessage> OpenPublishedImageAsync(
        string imageId,
        CancellationToken ct);

    // Counts one view of a published article. Only a daily visitor value is sent, never an address.
    Task<ApiStatus> TrackViewAsync(
        string slug,
        string visitorId,
        CancellationToken ct);
}
