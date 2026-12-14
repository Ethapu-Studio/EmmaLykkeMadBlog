using EmmaLykkeMadBlog.Repositories.Interfaces;
using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;
using Microsoft.Extensions.Caching.Memory;

namespace EmmaLykkeMadBlog.Services;

public class BlogViewService(
    IBlogViewRepository views,
    IBlogViewBuffer buffer,
    IMemoryCache cache,
    TimeProvider clock,
    ILogger<BlogViewService> logger) : IBlogViewService
{
    private static readonly TimeSpan IdCacheTime = TimeSpan.FromMinutes(5);

    public async Task<bool> RegisterViewAsync(string slug, string visitorId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(slug) ||
            slug.Length > BlogRules.MaxTitleLength ||
            slug.Any(char.IsControl))
            return false;

        var articleId = await GetPublishedIdAsync(slug, ct);
        if (articleId is null) return false;

        buffer.Add(articleId.Value, visitorId, Today());
        return true;
    }

    public async Task FlushAsync(CancellationToken ct)
    {
        var counts = buffer.Drain(Today());
        if (counts.Count == 0) return;

        try
        {
            await views.AddDailyViewsAsync(counts, ct);
            logger.LogInformation("Saved blog views for {Count} article-days", counts.Count);
        }
        catch (Exception ex)
        {
            buffer.Restore(counts); // tried again at the next flush
            logger.LogError("Saving blog views failed: {Error}", ex.GetType().Name);
        }
    }

    // Found ids are cached briefly so a view does not cost a database call. Misses are never cached.
    private async Task<int?> GetPublishedIdAsync(string slug, CancellationToken ct)
    {
        var key = $"blog:id:{slug}";
        if (cache.TryGetValue(key, out int cached)) return cached;

        var id = await views.GetPublishedIdBySlugAsync(slug, ct);
        if (id is null) return null;

        cache.Set(key, id.Value, IdCacheTime);
        return id.Value;
    }

    private DateOnly Today() => DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
}
