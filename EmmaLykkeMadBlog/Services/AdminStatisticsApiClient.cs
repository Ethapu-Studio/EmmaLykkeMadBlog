using System.Globalization;
using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Services;

// Access tokens remain exclusively on the frontend server.
public sealed class AdminStatisticsApiClient(
    HttpClient http,
    ILogger<AdminStatisticsApiClient> logger)
    : ApiClientBase(http, logger), IAdminStatisticsApiClient
{
    public Task<ApiResponse<AdminStatisticsResponse>> GetAsync(
        string accessToken,
        int days,
        CancellationToken ct) =>
        SendAsync<AdminStatisticsResponse>(
            HttpMethod.Get,
            "admin.statistics.get",
            "api/admin/statistics?days=" + days.ToString(CultureInfo.InvariantCulture),
            accessToken,
            null,
            ct);
}
