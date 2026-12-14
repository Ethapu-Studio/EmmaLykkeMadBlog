using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Services;

public sealed class SiteStatisticsCollector(TimeProvider clock) : ISiteStatisticsCollector
{
    // Protects memory: past this many distinct visitors in one day, new ones are no longer counted as unique.
    private const int MaxVisitorsPerDay = 100_000;

    private readonly object gate = new();
    private readonly Dictionary<DateOnly, DayEntry> days = new();

    public void RecordPageView(string? visitorId)
    {
        lock (gate)
        {
            var entry = GetEntry(Today());
            entry.PageViews = Add(entry.PageViews, 1);

            if (string.IsNullOrEmpty(visitorId)) return;

            entry.ConsentedPageViews = Add(entry.ConsentedPageViews, 1);

            if (entry.Visitors.Count < MaxVisitorsPerDay && entry.Visitors.Add(visitorId))
                entry.NewUniqueVisitors = Add(entry.NewUniqueVisitors, 1);
        }
    }

    public void RecordCrawler(string crawlerName)
    {
        var name = CrawlerCatalog.IsKnownName(crawlerName) ? crawlerName : CrawlerCatalog.OtherBotName;

        lock (gate)
        {
            var entry = GetEntry(Today());
            entry.Crawlers[name] = Add(entry.Crawlers.GetValueOrDefault(name), 1);
        }
    }

    public SiteStatisticsBatchRequest? Drain()
    {
        lock (gate)
        {
            var today = Today();
            var oldest = Oldest(today);
            var batch = new SiteStatisticsBatchRequest();

            foreach (var (day, entry) in days.OrderBy(d => d.Key))
            {
                // Days older than the API accepts are dropped instead of being retried forever.
                if (day >= oldest && entry.HasPending)
                    batch.Days.Add(entry.ToBatchDay(day));

                entry.ClearPending();
            }

            // Past days are fully drained above, so their visitor sets are not needed any more.
            foreach (var day in days.Keys.Where(d => d < today).ToList())
                days.Remove(day);

            return batch.Days.Count == 0 ? null : batch;
        }
    }

    public void Restore(SiteStatisticsBatchRequest batch)
    {
        lock (gate)
        {
            var today = Today();
            var oldest = Oldest(today);

            foreach (var restored in batch.Days)
            {
                // The API would refuse these days, so they are not kept.
                if (restored.Day < oldest || restored.Day > today) continue;

                var entry = GetEntry(restored.Day);
                entry.PageViews = Add(entry.PageViews, restored.PageViews);
                entry.ConsentedPageViews = Add(entry.ConsentedPageViews, restored.ConsentedPageViews);
                entry.NewUniqueVisitors = Add(entry.NewUniqueVisitors, restored.NewUniqueVisitors);

                foreach (var crawler in restored.Crawlers)
                    entry.Crawlers[crawler.Name] = Add(entry.Crawlers.GetValueOrDefault(crawler.Name), crawler.Requests);
            }
        }
    }

    private DateOnly Today() => DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);

    private static DateOnly Oldest(DateOnly today) =>
        today.AddDays(-(SiteStatisticsRules.MaxDaysPerBatch - 1));

    private DayEntry GetEntry(DateOnly day)
    {
        if (!days.TryGetValue(day, out var entry))
            days[day] = entry = new DayEntry();

        return entry;
    }

    private static int Add(int current, int extra) =>
        (int)Math.Min((long)current + extra, SiteStatisticsRules.MaxCount);

    private sealed class DayEntry
    {
        public HashSet<string> Visitors { get; } = new();
        public Dictionary<string, int> Crawlers { get; } = new();
        public int PageViews { get; set; }
        public int ConsentedPageViews { get; set; }
        public int NewUniqueVisitors { get; set; }

        public bool HasPending =>
            PageViews > 0 || ConsentedPageViews > 0 || NewUniqueVisitors > 0 || Crawlers.Count > 0;

        public void ClearPending()
        {
            PageViews = 0;
            ConsentedPageViews = 0;
            NewUniqueVisitors = 0;
            Crawlers.Clear();
        }

        // The numbers are kept consistent with each other, as the API requires.
        public SiteStatisticsDay ToBatchDay(DateOnly day)
        {
            var consented = Math.Min(ConsentedPageViews, PageViews);

            return new SiteStatisticsDay
            {
                Day = day,
                PageViews = PageViews,
                ConsentedPageViews = consented,
                NewUniqueVisitors = Math.Min(NewUniqueVisitors, consented),
                Crawlers = Crawlers
                    .Where(c => c.Value > 0)
                    .Select(c => new CrawlerCount { Name = c.Key, Requests = c.Value })
                    .ToList()
            };
        }
    }
}
