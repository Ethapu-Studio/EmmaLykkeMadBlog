using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Services.Interfaces;

public interface IAdminBlogService
{
    Task<AdminBlogArticleListResponse> GetArticlesAsync(
        int page,
        int pageSize,
        CancellationToken ct);

    Task<IReadOnlyList<AdminBlogCategoryResponse>>
        GetCategoriesAsync(CancellationToken ct);

    Task<AdminBlogResult> CreateCategoryAsync(
        Guid adminId,
        string? name,
        CancellationToken ct);

    Task<AdminBlogResult> RenameCategoryAsync(
        Guid adminId,
        int categoryId,
        string? name,
        CancellationToken ct);

    Task<AdminBlogResult> DeleteCategoryAsync(
        Guid adminId,
        int categoryId,
        CancellationToken ct);

    Task<AdminBlogResult> ReorderCategoriesAsync(
        Guid adminId,
        AdminCategoryOrderRequest request,
        CancellationToken ct);

    Task<AdminBlogResult> CreateArticleAsync(
        Guid adminId,
        AdminBlogCreateRequest request,
        CancellationToken ct);

    Task<AdminBlogEditResponse?> GetDraftAsync(
        int articleId,
        CancellationToken ct);

    Task<AdminBlogDraftResult> SaveDraftAsync(
        Guid adminId,
        int articleId,
        AdminBlogDraftRequest request,
        CancellationToken ct);

    Task<AdminBlogDraftResult> SaveArticleAsync(
        Guid adminId,
        AdminBlogAtomicSaveRequest request,
        CancellationToken ct);

    Task<AdminBlogDraftResult> PublishAsync(
        Guid adminId,
        int articleId,
        string? version,
        CancellationToken ct);

    Task<AdminBlogDraftResult> UnpublishAsync(
        Guid adminId,
        int articleId,
        string? version,
        CancellationToken ct);

    Task<AdminBlogDraftResult> DiscardDraftAsync(
        Guid adminId,
        int articleId,
        string? version,
        CancellationToken ct);

    Task<AdminBlogDraftResult> DeleteArticleAsync(
        Guid adminId,
        int articleId,
        string? version,
        CancellationToken ct);

    Task<AdminBlogResult> SetFeaturedAsync(
        Guid adminId,
        int articleId,
        bool isFeatured,
        CancellationToken ct);

    // Deletes an unpublished article only.
    Task<AdminBlogDraftResult> DeleteUnpublishedDraftAsync(
        Guid adminId,
        int articleId,
        DateTime expectedUpdatedAt,
        CancellationToken ct);
}
