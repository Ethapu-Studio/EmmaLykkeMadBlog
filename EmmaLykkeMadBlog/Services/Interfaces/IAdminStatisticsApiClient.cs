using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Services.Interfaces;

public interface IAdminStatisticsApiClient
{
    // The token is attached to this one request only. Expected failures come back as a status and never throw.
    Task<ApiResponse<AdminStatisticsResponse>> GetAsync(string accessToken, int days, CancellationToken ct);
}
