using EmmaLykkeMadBlog.Infrastructure;
using EmmaLykkeMadBlog.Infrastructure.Models;
using EmmaLykkeMadBlog.Repositories.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace EmmaLykkeMadBlog.Repositories;

public sealed class WebsiteSettingsRepository(
    EmmaLykkeMadDbContext db) : IWebsiteSettingsRepository
{
    public Task<WebsiteSettings?> GetAsync(
        bool tracked, CancellationToken ct)
    {
        IQueryable<WebsiteSettings> query = db.WebsiteSettings;

        if (!tracked)
            query = query.AsNoTracking();

        return query.SingleOrDefaultAsync(
            settings => settings.Id == 1, ct);
    }

    public void Add(WebsiteSettings settings) =>
        db.WebsiteSettings.Add(settings);

    public async Task SaveChangesAsync(CancellationToken ct) =>
        await db.SaveChangesAsync(ct);
}
