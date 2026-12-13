using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Services;

/// <summary>
/// Retrieves lightweight public sitemap information.
/// Uses a dedicated, bounded server-side HTTP client.
/// </summary>
public sealed class SitemapApiClient(
    HttpClient http,
    ILogger<SitemapApiClient> logger)
    : ApiClientBase(http, logger), ISitemapApiClient
{
    public Task<ApiResponse<SitemapResponse>>
        GetAsync(CancellationToken ct) =>
        GetAsync<SitemapResponse>(
            "sitemap.list",
            "api/sitemap",
            ct);
}
