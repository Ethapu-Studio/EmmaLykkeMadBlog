using System.Globalization;
using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Services;

public sealed class BlogApiClient(
    HttpClient http,
    ILogger<BlogApiClient> logger)
    : ApiClientBase(http, logger), IBlogApiClient
{
    public Task<ApiResponse<BlogArticleListResponse>>
        GetArticlesAsync(
            string? category,
            string? search,
            int page,
            int pageSize,
            CancellationToken ct)
    {
        page = Math.Clamp(page, 1, 10000);
        pageSize = Math.Clamp(pageSize, 1, 24);

        if (!ValidFilter(
                category,
                BlogRules.MaxCategoryNameLength) ||
            !ValidFilter(search, 200))
        {
            return Task.FromResult(
                new ApiResponse<BlogArticleListResponse>(
                    ApiStatus.Invalid));
        }

        var parameters = new List<string>
        {
            "page=" + page.ToString(
                CultureInfo.InvariantCulture),

            "pageSize=" + pageSize.ToString(
                CultureInfo.InvariantCulture)
        };

        if (!string.IsNullOrWhiteSpace(category))
        {
            parameters.Add(
                "category=" +
                Uri.EscapeDataString(category.Trim()));
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            parameters.Add(
                "search=" +
                Uri.EscapeDataString(search.Trim()));
        }

        return GetAsync<BlogArticleListResponse>(
            "blog.list",
            "api/blog?" + string.Join("&", parameters),
            ct);
    }

    public Task<ApiResponse<BlogArticleDetailResponse>>
        GetDetailAsync(
            string slug,
            CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(slug) ||
            slug.Length > BlogRules.MaxTitleLength ||
            slug.Any(char.IsControl))
        {
            return Task.FromResult(
                new ApiResponse<BlogArticleDetailResponse>(
                    ApiStatus.NotFound));
        }

        return GetAsync<BlogArticleDetailResponse>(
            "blog.detail",
            "api/blog/articles/" + Uri.EscapeDataString(slug),
            ct);
    }

    public Task<
        ApiResponse<IReadOnlyList<BlogCategoryResponse>>>
        GetCategoriesAsync(CancellationToken ct) =>
        GetAsync<IReadOnlyList<BlogCategoryResponse>>(
            "blog.categories",
            "api/blog/categories",
            ct);

    public Task<ApiStatus> TrackViewAsync(
        string slug,
        string visitorId,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(slug) ||
            slug.Length > BlogRules.MaxTitleLength ||
            slug.Any(char.IsControl))
        {
            return Task.FromResult(ApiStatus.NotFound);
        }

        return PostAsync(
            "blog.view",
            "api/blog/articles/" + Uri.EscapeDataString(slug) + "/view",
            new BlogViewRequest { VisitorId = visitorId },
            ct);
    }

    private static bool ValidFilter(
        string? value,
        int maximum) =>
        value is null ||
        (value.Length <= maximum &&
         !value.Any(char.IsControl));


    public Task<HttpResponseMessage>
        OpenPublishedImageAsync(
            string imageId,
            CancellationToken ct)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(
                imageId ?? "",
                @"\A[0-9a-f]{32}(?:-640)?\.webp\z",
                System.Text.RegularExpressions
                    .RegexOptions.CultureInvariant))
        {
            throw new ArgumentException(
                "Invalid published blog image identifier.",
                nameof(imageId));
        }

        // Fixed relative API route. No caller-supplied
        // host, authentication token or request headers.
        return Client.GetAsync(
            "api/blog-media/" + imageId,
            HttpCompletionOption.ResponseHeadersRead,
            ct);
    }
}
