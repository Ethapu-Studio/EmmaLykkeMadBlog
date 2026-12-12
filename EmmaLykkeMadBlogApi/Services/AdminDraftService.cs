using EmmaLykkeMadBlog.Infrastructure;
using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;
using Microsoft.EntityFrameworkCore;

namespace EmmaLykkeMadBlog.Services;

// Read-only query service. No changes are made to recipes,
// blog revisions, publication state or media storage.
public sealed class AdminDraftService(
    EmmaLykkeMadDbContext db)
    : IAdminDraftService
{
    public async Task<AdminDraftListResponse>
        GetDraftsAsync(
            string? kind,
            string? search,
            int page,
            int pageSize,
            CancellationToken ct)
    {
        if (!AdminDraftRules.Valid(
            kind, search, page, pageSize))
        {
            throw new ArgumentException(
                "Invalid draft filters.");
        }

        kind ??= AdminDraftKinds.All;

        // Recipes use their existing publication flag.
        var recipes = db.Recipe
            .AsNoTracking()
            .Where(r => !r.IsPublished);

        // Only unpublished articles with a draft
        // revision belong in the unified draft manager.
        var articles = db.BlogArticleRevision
            .AsNoTracking()
            .Where(r =>
                r.State == BlogRevisionState.Draft &&
                r.Article.PublishedAt == null);

        // Tab counters represent all saved drafts,
        // independently of the current search.
        var recipeCount = await recipes.CountAsync(ct);
        var blogCount = await articles.CountAsync(ct);

        var totalCount = recipeCount + blogCount;

        if (!string.IsNullOrWhiteSpace(search))
        {
            var escaped = EscapeLike(search.Trim());
            var pattern = "%" + escaped + "%";

            recipes = recipes.Where(r =>
                EF.Functions.ILike(
                    r.Title, pattern, "\\") ||
                EF.Functions.ILike(
                    r.Slug, pattern, "\\"));

            articles = articles.Where(r =>
                EF.Functions.ILike(
                    r.Title, pattern, "\\") ||
                EF.Functions.ILike(
                    r.Article.Slug, pattern, "\\"));
        }

        // Match the projected column types and names
        // before combining the two database queries.
        var recipeRows = recipes.Select(r =>
            new DraftRow
            {
                Id = r.Id,
                Kind = AdminDraftKinds.Recipe,
                Title = r.Title,
                Slug = r.Slug,
                UpdatedAt = r.UpdatedAt
            });

        var articleRows = articles.Select(r =>
            new DraftRow
            {
                Id = r.ArticleId,
                Kind = AdminDraftKinds.Blog,
                Title = r.Title,
                Slug = r.Article.Slug,
                UpdatedAt = r.UpdatedAt
            });

        IQueryable<DraftRow> query = kind switch
        {
            AdminDraftKinds.Recipe => recipeRows,
            AdminDraftKinds.Blog => articleRows,
            _ => recipeRows.Concat(articleRows)
        };

        // Avoid another count query when the result
        // count is already known.
        int filteredCount;

        if (string.IsNullOrWhiteSpace(search))
        {
            filteredCount = kind switch
            {
                AdminDraftKinds.Recipe => recipeCount,
                AdminDraftKinds.Blog => blogCount,
                _ => totalCount
            };
        }
        else
        {
            filteredCount =
                await query.CountAsync(ct);
        }

        var totalPages = (int)Math.Ceiling(
            filteredCount / (double)pageSize);

        page = Math.Min(
            page,
            Math.Max(1, totalPages));

        IReadOnlyList<AdminDraftItemResponse> items;

        if (filteredCount == 0)
        {
            items = [];
        }
        else
        {
            var rows = await query
                .OrderByDescending(r => r.UpdatedAt)
                .ThenBy(r => r.Kind)
                .ThenBy(r => r.Id)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync(ct);

            items = rows.Select(r =>
                new AdminDraftItemResponse(
                    r.Id,
                    r.Kind,
                    string.IsNullOrWhiteSpace(r.Title)
                        ? "Uden titel"
                        : r.Title,
                    r.Slug,
                    r.UpdatedAt))
                .ToArray();
        }

        return new AdminDraftListResponse(
            items,
            totalCount,
            recipeCount,
            blogCount,
            filteredCount,
            page,
            pageSize,
            totalPages);
    }

    private static string EscapeLike(string value) =>
        value
            .Replace("\\", "\\\\")
            .Replace("%", "\\%")
            .Replace("_", "\\_");

    private sealed class DraftRow
    {
        public int Id { get; set; }
        public string Kind { get; set; } = "";
        public string Title { get; set; } = "";
        public string Slug { get; set; } = "";
        public DateTime UpdatedAt { get; set; }
    }
}
