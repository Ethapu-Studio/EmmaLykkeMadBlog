using EmmaLykkeMadBlog.DTOs;

namespace EmmaLykkeMadBlog.Repositories.Interfaces;

public interface IBlogViewRepository
{
    // The id of a published article, or null when the slug is unknown or not published.
    Task<int?> GetPublishedIdBySlugAsync(string slug, CancellationToken ct);

    // Adds the counts to the daily rows (creating them if needed). One call.
    Task AddDailyViewsAsync(IReadOnlyList<BlogViewCount> counts, CancellationToken ct);
}
