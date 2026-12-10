using EmmaLykkeMadBlog.Infrastructure.Models;
using EmmaLykkeMadBlog.Repositories.Interfaces;
using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Npgsql;

namespace EmmaLykkeMadBlog.Services;

public sealed class WebsiteSettingsService(
    IWebsiteSettingsRepository repository,
    IMemoryCache cache,
    TimeProvider clock) : IWebsiteSettingsService
{
    private const string CacheKey = "website:palette";

    private static readonly SemaphoreSlim Gate = new(1, 1);

    private static readonly TimeSpan CacheLifetime =
        TimeSpan.FromMinutes(5);

    public async Task<WebsitePalette> GetPaletteAsync(
        CancellationToken ct)
    {
        if (cache.TryGetValue(
                CacheKey, out WebsitePalette? cached) &&
            cached is not null)
        {
            return cached;
        }

        await Gate.WaitAsync(ct);

        try
        {
            if (cache.TryGetValue(
                    CacheKey, out cached) &&
                cached is not null)
            {
                return cached;
            }

            var settings = await repository.GetAsync(false, ct);

            var palette =
                settings?.ToPalette() ?? WebsitePalette.Default;

            if (!palette.IsValid())
                palette = WebsitePalette.Default;

            cache.Set(CacheKey, palette, CacheLifetime);

            return palette;
        }
        finally
        {
            Gate.Release();
        }
    }

    public async Task<bool> UpdatePaletteAsync(
        WebsitePalette palette,
        CancellationToken ct)
    {
        if (!palette.IsValid())
            return false;

        await Gate.WaitAsync(ct);

        try
        {
            var settings = await repository.GetAsync(true, ct);

            if (settings is null)
            {
                settings = new WebsiteSettings();
                repository.Add(settings);
            }

            settings.ApplyPalette(palette);

            var now = clock.GetUtcNow().UtcDateTime;

            settings.UpdatedAt = now > settings.UpdatedAt
                ? now
                : settings.UpdatedAt.AddMilliseconds(1);

            await repository.SaveChangesAsync(ct);

            cache.Set(CacheKey, palette, CacheLifetime);

            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            cache.Remove(CacheKey);
            return false;
        }
        catch (DbUpdateException ex) when (
            ex.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation
            })
        {
            cache.Remove(CacheKey);
            return false;
        }
        finally
        {
            Gate.Release();
        }
    }
}
