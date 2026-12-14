using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Repositories.Interfaces;

public interface IAdminStatisticsRepository
{
    // The stored days that have numbers, oldest first. Days without traffic are not stored.
    Task<IReadOnlyList<AdminStatisticsDay>> GetSiteDaysAsync(
        DateOnly from, DateOnly to, CancellationToken ct);

    // Totals and the top list for the period, with the previous period's unique clicks for the same recipes.
    Task<AdminStatisticsContent> GetRecipesAsync(
        DateOnly from, DateOnly to, DateOnly previousFrom, DateOnly previousTo, int top, CancellationToken ct);

    Task<AdminStatisticsContent> GetBlogAsync(
        DateOnly from, DateOnly to, DateOnly previousFrom, DateOnly previousTo, int top, CancellationToken ct);

    // One entry per crawler name, most requests first.
    Task<IReadOnlyList<(string Name, int Requests, DateOnly LastSeen)>> GetCrawlersAsync(
        DateOnly from, DateOnly to, CancellationToken ct);
}
