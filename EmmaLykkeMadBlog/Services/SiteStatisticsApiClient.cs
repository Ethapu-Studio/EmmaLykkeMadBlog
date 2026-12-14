using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Services;

// Sends counted numbers to the API. Only numbers and crawler names are sent: never addresses, user agent text or visitor values.
public sealed class SiteStatisticsApiClient(
    HttpClient http,
    ILogger<SiteStatisticsApiClient> logger)
    : ApiClientBase(http, logger), ISiteStatisticsApiClient
{
    public Task<ApiStatus> SendSiteVisitsAsync(SiteStatisticsBatchRequest batch, CancellationToken ct) =>
        PostAsync("statistics.site_visits", "api/statistics/site-visits", batch, ct);
}
