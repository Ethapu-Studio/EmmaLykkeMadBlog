using EmmaLykkeMadBlog.Repositories.Interfaces;
using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Services;

public class AdminStatisticsService(
    IAdminStatisticsRepository statistics,
    TimeProvider clock) : IAdminStatisticsService
{
    public async Task<AdminStatisticsResponse?> GetAsync(int days, CancellationToken ct)
    {
        if (!AdminStatisticsRules.AllowedDays.Contains(days)) return null;

        // The period ends today (UTC), and the previous period has the same length right before it.
        var to = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var from = to.AddDays(-(days - 1));
        var previousTo = from.AddDays(-1);
        var previousFrom = previousTo.AddDays(-(days - 1));

        var storedDays = await statistics.GetSiteDaysAsync(from, to, ct);
        var recipes = await statistics.GetRecipesAsync(from, to, previousFrom, previousTo, AdminStatisticsRules.TopCount, ct);
        var blog = await statistics.GetBlogAsync(from, to, previousFrom, previousTo, AdminStatisticsRules.TopCount, ct);
        var crawlers = await statistics.GetCrawlersAsync(from, to, ct);

        // Days without traffic are not stored, so they are filled in as zero.
        var byDate = storedDays.ToDictionary(d => d.Date);
        var allDays = new List<AdminStatisticsDay>(days);

        for (var i = 0; i < days; i++)
        {
            var date = from.AddDays(i);
            allDays.Add(byDate.TryGetValue(date, out var stored) ? stored : new AdminStatisticsDay(date, 0, 0, 0));
        }

        var overview = new AdminStatisticsOverview(
            allDays.Sum(d => d.PageViews),
            allDays.Sum(d => d.ConsentedPageViews),
            allDays.Sum(d => d.UniqueVisitors),
            allDays);

        var crawlerRows = crawlers
            .Select(c => new AdminStatisticsCrawlerRow(c.Name, KindOf(c.Name), c.Requests, c.LastSeen))
            .ToList();

        return new AdminStatisticsResponse(
            days, from, to, AdminStatisticsRules.DataDelayMinutes,
            overview, recipes, blog, crawlerRows);
    }

    private static string KindOf(string name)
    {
        var known = CrawlerCatalog.Known.FirstOrDefault(c => c.Name == name);
        return (known?.Kind ?? CrawlerKind.Other).ToString();
    }
}
