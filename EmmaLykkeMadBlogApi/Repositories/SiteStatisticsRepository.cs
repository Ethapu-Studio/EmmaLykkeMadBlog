using EmmaLykkeMadBlog.Infrastructure;
using EmmaLykkeMadBlog.Infrastructure.Models;
using EmmaLykkeMadBlog.Repositories.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;
using Microsoft.EntityFrameworkCore;

namespace EmmaLykkeMadBlog.Repositories;

public class SiteStatisticsRepository(EmmaLykkeMadDbContext db) : ISiteStatisticsRepository
{
    // EF Core only. The numbers are added to what is already stored for the day.
    public async Task AddDailyAsync(IReadOnlyList<SiteStatisticsDay> days, CancellationToken ct)
    {
        var dates = days.Select(d => d.Day).Distinct().ToList();

        var siteRows = await db.SiteVisitDaily
            .Where(r => dates.Contains(r.VisitDate))
            .ToDictionaryAsync(r => r.VisitDate, ct);

        var crawlerRows = await db.CrawlerVisitDaily
            .Where(r => dates.Contains(r.VisitDate))
            .ToDictionaryAsync(r => (r.CrawlerName, r.VisitDate), ct);

        foreach (var day in days)
        {
            if (day.PageViews > 0 || day.ConsentedPageViews > 0 || day.NewUniqueVisitors > 0)
            {
                if (siteRows.TryGetValue(day.Day, out var site))
                {
                    site.PageViews += day.PageViews;
                    site.ConsentedPageViews += day.ConsentedPageViews;
                    site.UniqueVisitors += day.NewUniqueVisitors;
                }
                else
                {
                    var created = new SiteVisitDaily
                    {
                        VisitDate = day.Day,
                        PageViews = day.PageViews,
                        ConsentedPageViews = day.ConsentedPageViews,
                        UniqueVisitors = day.NewUniqueVisitors
                    };

                    db.SiteVisitDaily.Add(created);
                    siteRows[day.Day] = created;
                }
            }

            foreach (var crawler in day.Crawlers)
            {
                var key = (crawler.Name, day.Day);

                if (crawlerRows.TryGetValue(key, out var row))
                {
                    row.Requests += crawler.Requests;
                }
                else
                {
                    var created = new CrawlerVisitDaily
                    {
                        CrawlerName = crawler.Name,
                        VisitDate = day.Day,
                        Requests = crawler.Requests
                    };

                    db.CrawlerVisitDaily.Add(created);
                    crawlerRows[key] = created;
                }
            }
        }

        await db.SaveChangesAsync(ct);
    }
}
