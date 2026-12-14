using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Services.Interfaces;

public interface ISiteStatisticsApiClient
{
    // Sends one batch of counted numbers. Expected failures never throw; they come back as a status.
    Task<ApiStatus> SendSiteVisitsAsync(SiteStatisticsBatchRequest batch, CancellationToken ct);
}
