using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Services.Interfaces;

public interface IWebsiteSettingsService
{
    Task<WebsitePalette> GetPaletteAsync(
        CancellationToken ct);

    Task<bool> UpdatePaletteAsync(
        WebsitePalette palette,
        CancellationToken ct);
}
