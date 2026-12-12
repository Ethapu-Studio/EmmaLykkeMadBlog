using System.Globalization;
using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Services;

// Access tokens remain exclusively on the frontend server.
public sealed class AdminBlogApiClient(
    HttpClient http,
    ILogger<AdminBlogApiClient> logger)
    : ApiClientBase(http, logger), IAdminBlogApiClient
{
    private const string Root = "api/admin/blog";

    public Task<ApiResponse<AdminBlogArticleListResponse>>
        GetArticlesAsync(
            string accessToken,
            int page,
            int pageSize,
            CancellationToken ct)
    {
        page = Math.Clamp(page, 1, 10000);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var url = Root +
            "?page=" +
            page.ToString(CultureInfo.InvariantCulture) +
            "&pageSize=" +
            pageSize.ToString(CultureInfo.InvariantCulture);

        return SendBlogAsync<AdminBlogArticleListResponse>(
            HttpMethod.Get,
            "admin.blog.list",
            url,
            accessToken,
            null,
            ct);
    }

    public Task<ApiResponse<AdminBlogSaveResponse>>
        CreateArticleAsync(
            string accessToken,
            AdminBlogCreateRequest request,
            CancellationToken ct) =>
        SendBlogAsync<AdminBlogSaveResponse>(
            HttpMethod.Post,
            "admin.blog.create",
            Root,
            accessToken,
            request,
            ct);

    public Task<ApiResponse<AdminBlogEditResponse>>
        GetDraftAsync(
            string accessToken,
            int articleId,
            CancellationToken ct) =>
        SendForIdAsync<AdminBlogEditResponse>(
            HttpMethod.Get,
            "admin.blog.get",
            articleId,
            "",
            accessToken,
            null,
            ct);

    public Task<ApiResponse<AdminBlogSaveResponse>>
        SaveDraftAsync(
            string accessToken,
            int articleId,
            AdminBlogDraftRequest request,
            CancellationToken ct) =>
        SendForIdAsync<AdminBlogSaveResponse>(
            HttpMethod.Put,
            "admin.blog.save_draft",
            articleId,
            "/draft",
            accessToken,
            request,
            ct);

    public Task<ApiResponse<AdminBlogSaveResponse>>
        PublishAsync(
            string accessToken,
            int articleId,
            string version,
            CancellationToken ct) =>
        SendForIdAsync<AdminBlogSaveResponse>(
            HttpMethod.Post,
            "admin.blog.publish",
            articleId,
            "/publish",
            accessToken,
            new AdminBlogPublishRequest(version),
            ct);

    public Task<ApiResponse<AdminBlogSaveResponse>>
        UnpublishAsync(
            string accessToken,
            int articleId,
            string version,
            CancellationToken ct) =>
        SendForIdAsync<AdminBlogSaveResponse>(
            HttpMethod.Post,
            "admin.blog.unpublish",
            articleId,
            "/unpublish",
            accessToken,
            new AdminBlogPublishRequest(version),
            ct);

    public Task<ApiResponse<AdminBlogSaveResponse>>
        DiscardDraftAsync(
            string accessToken,
            int articleId,
            string version,
            CancellationToken ct) =>
        SendForIdAsync<AdminBlogSaveResponse>(
            HttpMethod.Post,
            "admin.blog.discard_draft",
            articleId,
            "/discard-draft",
            accessToken,
            new AdminBlogPublishRequest(version),
            ct,
            allowEmptySuccess: true);

    public Task<ApiResponse<object>>
        DeleteArticleAsync(
            string accessToken,
            int articleId,
            string version,
            CancellationToken ct) =>
        SendForIdAsync<object>(
            HttpMethod.Post,
            "admin.blog.delete",
            articleId,
            "/delete",
            accessToken,
            new AdminBlogPublishRequest(version),
            ct,
            allowEmptySuccess: true);

    public Task<ApiResponse<object>>
        SetFeaturedAsync(
            string accessToken,
            int articleId,
            bool isFeatured,
            CancellationToken ct) =>
        SendForIdAsync<object>(
            HttpMethod.Put,
            "admin.blog.featured",
            articleId,
            "/featured",
            accessToken,
            new AdminBlogFeatureRequest(isFeatured),
            ct,
            allowEmptySuccess: true);

    // ---------- Categories ----------

    public Task<
        ApiResponse<IReadOnlyList<AdminBlogCategoryResponse>>>
        GetCategoriesAsync(
            string accessToken,
            CancellationToken ct) =>
        SendBlogAsync<IReadOnlyList<AdminBlogCategoryResponse>>(
            HttpMethod.Get,
            "admin.blog.categories",
            Root + "/categories",
            accessToken,
            null,
            ct);

    public Task<ApiResponse<object>>
        CreateCategoryAsync(
            string accessToken,
            string name,
            CancellationToken ct) =>
        SendBlogAsync<object>(
            HttpMethod.Post,
            "admin.blog.categories.create",
            Root + "/categories",
            accessToken,
            new AdminBlogCategoryRequest(name),
            ct,
            allowEmptySuccess: true);

    public Task<ApiResponse<object>>
        RenameCategoryAsync(
            string accessToken,
            int categoryId,
            string name,
            CancellationToken ct) =>
        SendCategoryAsync(
            HttpMethod.Put,
            "admin.blog.categories.rename",
            categoryId,
            accessToken,
            new AdminBlogCategoryRequest(name),
            ct);

    public Task<ApiResponse<object>>
        DeleteCategoryAsync(
            string accessToken,
            int categoryId,
            CancellationToken ct) =>
        SendCategoryAsync(
            HttpMethod.Delete,
            "admin.blog.categories.delete",
            categoryId,
            accessToken,
            null,
            ct);

    public Task<ApiResponse<object>>
        ReorderCategoriesAsync(
            string accessToken,
            AdminCategoryOrderRequest request,
            CancellationToken ct) =>
        SendBlogAsync<object>(
            HttpMethod.Put,
            "admin.blog.categories.reorder",
            Root + "/categories/order",
            accessToken,
            request,
            ct,
            allowEmptySuccess: true);

    // ---------- Shared request helpers ----------

    private Task<ApiResponse<TResult>>
        SendForIdAsync<TResult>(
            HttpMethod method,
            string operation,
            int articleId,
            string suffix,
            string accessToken,
            object? body,
            CancellationToken ct,
            bool allowEmptySuccess = false)
        where TResult : class
    {
        if (articleId <= 0)
        {
            return Task.FromResult(
                new ApiResponse<TResult>(
                    ApiStatus.NotFound));
        }

        var url = Root + "/" +
            articleId.ToString(
                CultureInfo.InvariantCulture) +
            suffix;

        return SendBlogAsync<TResult>(
            method,
            operation,
            url,
            accessToken,
            body,
            ct,
            allowEmptySuccess);
    }

    private Task<ApiResponse<object>>
        SendCategoryAsync(
            HttpMethod method,
            string operation,
            int categoryId,
            string accessToken,
            object? body,
            CancellationToken ct)
    {
        if (categoryId <= 0)
        {
            return Task.FromResult(
                new ApiResponse<object>(
                    ApiStatus.NotFound));
        }

        var url = Root + "/categories/" +
            categoryId.ToString(
                CultureInfo.InvariantCulture);

        return SendBlogAsync<object>(
            method,
            operation,
            url,
            accessToken,
            body,
            ct,
            allowEmptySuccess: true);
    }

    private Task<ApiResponse<TResult>>
        SendBlogAsync<TResult>(
            HttpMethod method,
            string operation,
            string url,
            string accessToken,
            object? body,
            CancellationToken ct,
            bool allowEmptySuccess = false)
        where TResult : class
    {
        if (string.IsNullOrWhiteSpace(accessToken))
        {
            return Task.FromResult(
                new ApiResponse<TResult>(
                    ApiStatus.Denied));
        }

        return SendAsync<TResult>(
            method,
            operation,
            url,
            accessToken,
            body,
            ct,
            useStructuredErrors: true,
            allowEmptySuccess: allowEmptySuccess);
    }

    public Task<ApiResponse<AdminBlogSaveResponse>>
        SaveArticleAsync(
            string accessToken,
            AdminBlogAtomicSaveRequest request,
            CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(accessToken))
        {
            return Task.FromResult(
                new ApiResponse<AdminBlogSaveResponse>(
                    ApiStatus.Denied));
        }

        return SendAsync<AdminBlogSaveResponse>(
            HttpMethod.Post,
            "admin.blog.save",
            "api/admin/blog/save",
            accessToken,
            request,
            ct,
            useStructuredErrors: true);
    }
}
