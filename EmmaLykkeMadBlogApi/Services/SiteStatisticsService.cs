using EmmaLykkeMadBlog.Repositories.Interfaces;
using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Services;

public class SiteStatisticsService(
    ISiteStatisticsRepository statistics,
    TimeProvider clock) : ISiteStatisticsService
{
    public async Task<bool> AddBatchAsync(SiteStatisticsBatchRequest request, CancellationToken ct)
    {
        if (!IsValid(request)) return false;

        await statistics.AddDailyAsync(request.Days, ct);
        return true;
    }

    // Everything is checked before anything is saved, so an invalid batch never changes a number.
    private bool IsValid(SiteStatisticsBatchRequest? request)
    {
        if (request?.Days is null ||
            request.Days.Count < 1 ||
            request.Days.Count > SiteStatisticsRules.MaxDaysPerBatch)
            return false;

        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var oldest = today.AddDays(-(SiteStatisticsRules.MaxDaysPerBatch - 1));
        var seenDays = new HashSet<DateOnly>();

        foreach (var day in request.Days)
        {
            if (day is null ||
                day.Day < oldest ||
                day.Day > today ||
                !seenDays.Add(day.Day))
                return false;

            if (!InRange(day.PageViews) ||
                !InRange(day.ConsentedPageViews) ||
                !InRange(day.NewUniqueVisitors))
                return false;

            // The numbers must be consistent with each other.
            if (day.ConsentedPageViews > day.PageViews ||
                day.NewUniqueVisitors > day.ConsentedPageViews)
                return false;

            if (day.Crawlers is null ||
                day.Crawlers.Count > SiteStatisticsRules.MaxCrawlersPerDay)
                return false;

            var seenCrawlers = new HashSet<string>(StringComparer.Ordinal);

            foreach (var crawler in day.Crawlers)
            {
                if (crawler is null ||
                    crawler.Requests < 1 ||
                    crawler.Requests > SiteStatisticsRules.MaxCount ||
                    !CrawlerCatalog.IsKnownName(crawler.Name) ||
                    !seenCrawlers.Add(crawler.Name))
                    return false;
            }
        }

        return true;
    }

    private static bool InRange(int value) =>
        value >= 0 && value <= SiteStatisticsRules.MaxCount;
}
