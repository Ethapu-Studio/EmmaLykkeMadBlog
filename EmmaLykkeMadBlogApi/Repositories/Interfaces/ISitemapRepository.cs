using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Repositories.Interfaces;

public interface ISitemapRepository
{
    /// <summary>
    /// Returns only currently published content.
    /// Returns null if the supported sitemap capacity
    /// would be exceeded.
    /// </summary>
    Task<IReadOnlyList<SitemapContentEntry>?>
        GetPublishedEntriesAsync(CancellationToken ct);
}
