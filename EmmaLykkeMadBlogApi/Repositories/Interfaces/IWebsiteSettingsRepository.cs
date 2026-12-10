using EmmaLykkeMadBlog.Infrastructure.Models;

namespace EmmaLykkeMadBlog.Repositories.Interfaces;

public interface IWebsiteSettingsRepository
{
    Task<WebsiteSettings?> GetAsync(
        bool tracked, CancellationToken ct);

    void Add(WebsiteSettings settings);

    Task SaveChangesAsync(CancellationToken ct);
}
