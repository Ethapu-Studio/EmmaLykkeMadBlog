using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Infrastructure;
using EmmaLykkeMadBlog.Infrastructure.Models;
using EmmaLykkeMadBlog.Repositories.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;
using Microsoft.EntityFrameworkCore;

namespace EmmaLykkeMadBlog.Repositories;

public class BlogViewRepository(EmmaLykkeMadDbContext db) : IBlogViewRepository
{
    // Same meaning of "published" as the public blog queries: the published revision of an article that has a publish date.
    public async Task<int?> GetPublishedIdBySlugAsync(string slug, CancellationToken ct) =>
        await db.BlogArticleRevision
            .AsNoTracking()
            .Where(r => r.State == BlogRevisionState.Published
                        && r.Article.PublishedAt != null
                        && r.Article.Slug == slug)
            .Select(r => (int?)r.ArticleId)
            .FirstOrDefaultAsync(ct);

    // Adds the counts to the daily rows, creating rows that do not exist yet. Articles that no longer exist are skipped.
    // Done with EF Core only: one query reads the existing rows, then one SaveChanges writes everything together.
    public async Task AddDailyViewsAsync(IReadOnlyList<BlogViewCount> counts, CancellationToken ct)
    {
        var ids = counts.Select(c => c.ArticleId).Distinct().ToList();
        var days = counts.Select(c => c.Day).Distinct().ToList();

        // Every existing article once, together with its daily rows for these days (none gives null).
        var rows = await (
            from article in db.BlogArticle.Where(a => ids.Contains(a.Id))
            join daily in db.BlogViewDaily.Where(d => days.Contains(d.ViewDate))
                on article.Id equals daily.BlogArticleId into joined
            from daily in joined.DefaultIfEmpty()
            select new { article.Id, Daily = daily })
            .ToListAsync(ct);

        var knownArticles = rows.Select(r => r.Id).ToHashSet();
        var existing = rows
            .Where(r => r.Daily is not null)
            .ToDictionary(r => (r.Id, r.Daily!.ViewDate), r => r.Daily!);

        foreach (var count in counts.Where(c => knownArticles.Contains(c.ArticleId)))
        {
            if (existing.TryGetValue((count.ArticleId, count.Day), out var row))
            {
                row.Views += count.Views;
                row.UniqueVisitors += count.NewVisitors;
            }
            else
            {
                db.BlogViewDaily.Add(new BlogViewDaily
                {
                    BlogArticleId = count.ArticleId,
                    ViewDate = count.Day,
                    Views = count.Views,
                    UniqueVisitors = count.NewVisitors
                });
            }
        }

        await db.SaveChangesAsync(ct);
    }
}
