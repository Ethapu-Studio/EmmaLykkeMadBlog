using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Repositories.Interfaces;

public interface ISiteStatisticsRepository
{
    // Adds the numbers to the daily rows, creating rows that do not exist yet.
    // Two reads (site rows, crawler rows) and one save.
    Task AddDailyAsync(IReadOnlyList<SiteStatisticsDay> days, CancellationToken ct);
}
