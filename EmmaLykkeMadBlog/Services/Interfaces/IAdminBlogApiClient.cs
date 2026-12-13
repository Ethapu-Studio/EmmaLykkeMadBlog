using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Services.Interfaces;

public interface IAdminBlogApiClient
{
    Task<ApiResponse<AdminBlogArticleListResponse>>
        GetArticlesAsync(
            string accessToken,
            int page,
            int pageSize,
            CancellationToken ct);

    Task<ApiResponse<AdminBlogSaveResponse>>
        CreateArticleAsync(
            string accessToken,
            AdminBlogCreateRequest request,
            CancellationToken ct);

    Task<ApiResponse<AdminBlogEditResponse>>
        GetDraftAsync(
            string accessToken,
            int articleId,
            CancellationToken ct);

    Task<ApiResponse<AdminBlogSaveResponse>>
        SaveDraftAsync(
            string accessToken,
            int articleId,
            AdminBlogDraftRequest request,
            CancellationToken ct);

    Task<ApiResponse<AdminBlogSaveResponse>>
        PublishAsync(
            string accessToken,
            int articleId,
            string version,
            CancellationToken ct);

    Task<ApiResponse<AdminBlogSaveResponse>>
        UnpublishAsync(
            string accessToken,
            int articleId,
            string version,
            CancellationToken ct);

    Task<ApiResponse<AdminBlogSaveResponse>>
        DiscardDraftAsync(
            string accessToken,
            int articleId,
            string version,
            CancellationToken ct);

    Task<ApiResponse<object>>
        DeleteArticleAsync(
            string accessToken,
            int articleId,
            string version,
            CancellationToken ct);

    Task<ApiResponse<object>>
        SetFeaturedAsync(
            string accessToken,
            int articleId,
            bool isFeatured,
            CancellationToken ct);

    Task<ApiResponse<IReadOnlyList<AdminBlogCategoryResponse>>>
        GetCategoriesAsync(
            string accessToken,
            CancellationToken ct);

    Task<ApiResponse<object>>
        CreateCategoryAsync(
            string accessToken,
            string name,
            CancellationToken ct);

    Task<ApiResponse<object>>
        RenameCategoryAsync(
            string accessToken,
            int categoryId,
            string name,
            CancellationToken ct);

    Task<ApiResponse<object>>
        DeleteCategoryAsync(
            string accessToken,
            int categoryId,
            CancellationToken ct);

    Task<ApiResponse<object>>
        ReorderCategoriesAsync(
            string accessToken,
            AdminCategoryOrderRequest request,
            CancellationToken ct);

    Task<ApiResponse<AdminBlogSaveResponse>>
        SaveArticleAsync(
            string accessToken,
            AdminBlogAtomicSaveRequest request,
            CancellationToken ct);

    Task<ApiResponse<AdminBlogReferenceSearchResponse>>
        SearchReferencesAsync(
            string accessToken,
            string kind,
            string? search,
            int? excludeArticleId,
            IReadOnlyCollection<int> selectedIds,
            CancellationToken ct);


    Task<HttpResponseMessage> UploadBlogImageAsync(
        string accessToken,
        Stream image,
        long contentLength,
        CancellationToken ct);

    Task<ApiResponse<AdminBlogImageLibraryResponse>>
        GetImageLibraryAsync(
            string accessToken,
            int page,
            int pageSize,
            CancellationToken ct);

    // Caller owns the returned HTTP response.
    // Response bodies are consumed without buffering
    // the complete private image in frontend memory.
    Task<HttpResponseMessage> OpenBlogImageSourceAsync(
        string accessToken,
        Guid sourceId,
        CancellationToken ct);

    Task<HttpResponseMessage> OpenBlogImagePreviewAsync(
        string accessToken,
        Guid sourceId,
        BlogImageFormat format,
        ImageCrop crop,
        CancellationToken ct);
}
