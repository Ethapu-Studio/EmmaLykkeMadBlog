using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Services.Interfaces;

public interface ISitemapApiClient
{
    Task<ApiResponse<SitemapResponse>>
        GetAsync(CancellationToken ct);
}
