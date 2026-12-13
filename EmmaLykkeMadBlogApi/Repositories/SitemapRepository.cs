using EmmaLykkeMadBlog.Infrastructure;
using EmmaLykkeMadBlog.Repositories.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;
using Microsoft.EntityFrameworkCore;

namespace EmmaLykkeMadBlog.Repositories;

/// <summary>
/// Reads lightweight sitemap entries directly from
/// the current published database state.
/// </summary>
public sealed class SitemapRepository(
    EmmaLykkeMadDbContext db) : ISitemapRepository
{
    public async Task<IReadOnlyList<SitemapContentEntry>?>
        GetPublishedEntriesAsync(CancellationToken ct)
    {
        var recipes = db.Recipe
            .AsNoTracking()
            .Where(recipe => recipe.IsPublished)
            .Select(recipe => new
            {
                Kind = SitemapContentKind.Recipe,
                recipe.Slug,
                recipe.UpdatedAt
            });

        var articles = db.BlogArticleRevision
            .AsNoTracking()
            .Where(revision =>
                revision.State == BlogRevisionState.Published &&
                revision.Article.PublishedAt != null)
            .Select(revision => new
            {
                Kind = SitemapContentKind.Article,
                Slug = revision.Article.Slug,
                revision.UpdatedAt
            });

        // A combined SQL query provides one statement-level
        // snapshot across recipes and published blog revisions.
        //
        // Retrieve one extra entry to detect capacity overflow,
        // rather than silently returning an incomplete sitemap.
        var rows = await recipes
            .Concat(articles)
            .OrderBy(entry => entry.Kind)
            .ThenBy(entry => entry.Slug)
            .Take(SitemapRules.MaxContentEntries + 1)
            .ToListAsync(ct);

        if (rows.Count > SitemapRules.MaxContentEntries)
            return null;

        var entries =
            new List<SitemapContentEntry>(rows.Count);

        foreach (var row in rows)
        {
            ct.ThrowIfCancellationRequested();

            // Do not expose malformed stored identifiers as
            // public links. Reject the response rather than
            // silently omit an otherwise published record.
            if (!PublicWebsiteUrls.IsValidSlug(row.Slug))
                return null;

            entries.Add(new SitemapContentEntry(
                row.Kind,
                row.Slug,
                row.UpdatedAt));
        }

        return entries;
    }
}
