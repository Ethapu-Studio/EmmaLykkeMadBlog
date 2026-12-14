using EmmaLykkeMadBlog.Infrastructure;
using EmmaLykkeMadBlog.Infrastructure.Models;
using EmmaLykkeMadBlog.Repositories.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;
using Microsoft.EntityFrameworkCore;

namespace EmmaLykkeMadBlog.Repositories;

// Reads counters only. EF Core only: no raw SQL.
public class AdminStatisticsRepository(EmmaLykkeMadDbContext db) : IAdminStatisticsRepository
{
    public async Task<IReadOnlyList<AdminStatisticsDay>> GetSiteDaysAsync(
        DateOnly from, DateOnly to, CancellationToken ct) =>
        await db.SiteVisitDaily
            .AsNoTracking()
            .Where(r => r.VisitDate >= from && r.VisitDate <= to)
            .OrderBy(r => r.VisitDate)
            .Select(r => new AdminStatisticsDay(
                r.VisitDate,
                r.PageViews,
                r.ConsentedPageViews,
                r.UniqueVisitors))
            .ToListAsync(ct);

    public async Task<AdminStatisticsContent> GetRecipesAsync(
        DateOnly from, DateOnly to, DateOnly previousFrom, DateOnly previousTo, int top, CancellationToken ct)
    {
        var current = db.RecipeViewDaily
            .AsNoTracking()
            .Where(v => v.ViewDate >= from && v.ViewDate <= to);

        var totals = await current
            .GroupBy(v => 1)
            .Select(g => new { Views = g.Sum(v => v.Views), Unique = g.Sum(v => v.UniqueVisitors) })
            .SingleOrDefaultAsync(ct);

        var ranked = await current
            .GroupBy(v => v.RecipeId)
            .Select(g => new
            {
                RecipeId = g.Key,
                Views = g.Sum(v => v.Views),
                Unique = g.Sum(v => v.UniqueVisitors)
            })
            .OrderByDescending(x => x.Unique)
            .ThenByDescending(x => x.Views)
            .ThenBy(x => x.RecipeId)
            .Take(top)
            .ToListAsync(ct);

        var ids = ranked.Select(x => x.RecipeId).ToList();

        var recipes = await db.Recipe
            .AsNoTracking()
            .Where(r => ids.Contains(r.Id))
            .Select(r => new { r.Id, r.Title, r.Slug })
            .ToDictionaryAsync(r => r.Id, ct);

        var previous = await db.RecipeViewDaily
            .AsNoTracking()
            .Where(v => ids.Contains(v.RecipeId) && v.ViewDate >= previousFrom && v.ViewDate <= previousTo)
            .GroupBy(v => v.RecipeId)
            .Select(g => new { RecipeId = g.Key, Unique = g.Sum(v => v.UniqueVisitors) })
            .ToDictionaryAsync(x => x.RecipeId, x => x.Unique, ct);

        var rows = new List<AdminStatisticsContentRow>();

        foreach (var item in ranked)
        {
            if (!recipes.TryGetValue(item.RecipeId, out var recipe)) continue;

            rows.Add(new AdminStatisticsContentRow(
                recipe.Slug,
                recipe.Title,
                item.Views,
                item.Unique,
                previous.GetValueOrDefault(item.RecipeId)));
        }

        return new AdminStatisticsContent(totals?.Views ?? 0, totals?.Unique ?? 0, rows);
    }

    public async Task<AdminStatisticsContent> GetBlogAsync(
        DateOnly from, DateOnly to, DateOnly previousFrom, DateOnly previousTo, int top, CancellationToken ct)
    {
        var current = db.BlogViewDaily
            .AsNoTracking()
            .Where(v => v.ViewDate >= from && v.ViewDate <= to);

        var totals = await current
            .GroupBy(v => 1)
            .Select(g => new { Views = g.Sum(v => v.Views), Unique = g.Sum(v => v.UniqueVisitors) })
            .SingleOrDefaultAsync(ct);

        var ranked = await current
            .GroupBy(v => v.BlogArticleId)
            .Select(g => new
            {
                ArticleId = g.Key,
                Views = g.Sum(v => v.Views),
                Unique = g.Sum(v => v.UniqueVisitors)
            })
            .OrderByDescending(x => x.Unique)
            .ThenByDescending(x => x.Views)
            .ThenBy(x => x.ArticleId)
            .Take(top)
            .ToListAsync(ct);

        var ids = ranked.Select(x => x.ArticleId).ToList();

        var articles = await db.BlogArticle
            .AsNoTracking()
            .Where(a => ids.Contains(a.Id))
            .Select(a => new { a.Id, a.Slug })
            .ToDictionaryAsync(a => a.Id, a => a.Slug, ct);

        // The title of the published version. An article has at most one published revision.
        var titles = await db.BlogArticleRevision
            .AsNoTracking()
            .Where(r => ids.Contains(r.ArticleId) && r.State == BlogRevisionState.Published)
            .Select(r => new { r.ArticleId, r.Title })
            .ToDictionaryAsync(r => r.ArticleId, r => r.Title, ct);

        var previous = await db.BlogViewDaily
            .AsNoTracking()
            .Where(v => ids.Contains(v.BlogArticleId) && v.ViewDate >= previousFrom && v.ViewDate <= previousTo)
            .GroupBy(v => v.BlogArticleId)
            .Select(g => new { ArticleId = g.Key, Unique = g.Sum(v => v.UniqueVisitors) })
            .ToDictionaryAsync(x => x.ArticleId, x => x.Unique, ct);

        var rows = new List<AdminStatisticsContentRow>();

        foreach (var item in ranked)
        {
            if (!articles.TryGetValue(item.ArticleId, out var slug)) continue;

            rows.Add(new AdminStatisticsContentRow(
                slug,
                titles.GetValueOrDefault(item.ArticleId) ?? slug,
                item.Views,
                item.Unique,
                previous.GetValueOrDefault(item.ArticleId)));
        }

        return new AdminStatisticsContent(totals?.Views ?? 0, totals?.Unique ?? 0, rows);
    }

    public async Task<IReadOnlyList<(string Name, int Requests, DateOnly LastSeen)>> GetCrawlersAsync(
        DateOnly from, DateOnly to, CancellationToken ct)
    {
        var rows = await db.CrawlerVisitDaily
            .AsNoTracking()
            .Where(r => r.VisitDate >= from && r.VisitDate <= to)
            .GroupBy(r => r.CrawlerName)
            .Select(g => new
            {
                Name = g.Key,
                Requests = g.Sum(r => r.Requests),
                LastSeen = g.Max(r => r.VisitDate)
            })
            .OrderByDescending(x => x.Requests)
            .ThenBy(x => x.Name)
            .ToListAsync(ct);

        return rows.Select(r => (r.Name, r.Requests, r.LastSeen)).ToList();
    }
}
