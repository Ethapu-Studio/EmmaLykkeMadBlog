namespace EmmaLykkeMadBlog.Utility.Models;

public sealed record AdminBlogCreateRequest(string? Title);

public sealed record AdminBlogArticleListResponse(
    IReadOnlyList<AdminBlogArticleSummary> Items,
    int TotalCount,
    int Page,
    int PageSize,
    int TotalPages);

/// <summary>
/// Creates or updates an article and applies its requested
/// publication state in a single database transaction.
/// ArticleId is null only when creating a new article.
/// </summary>
public sealed record AdminBlogAtomicSaveRequest(
    int? ArticleId,
    bool IsPublished,
    AdminBlogDraftRequest Draft);

/// <summary>
/// Lightweight selectable content. The article editor
/// stores only the selected reference ID.
/// </summary>
public sealed record AdminBlogReferenceItem(
    int Id,
    string Slug,
    string Title,
    int DurationMinutes,
    string? ImagePath,
    bool IsPublished);

/// <summary>
/// Saved selections are returned separately from new
/// search matches, so missing references can be detected.
/// </summary>
public sealed record AdminBlogReferenceSearchResponse(
    IReadOnlyList<AdminBlogReferenceItem> Selected,
    IReadOnlyList<AdminBlogReferenceItem> Matches);

public static class BlogReferenceSearchRules
{
    public const string Recipe = "recipe";
    public const string Article = "article";

    public const int MaxSearchLength = 200;
    public const int MaxResults = 25;

    // One article can contain up to MaxBlocks references.
    // The existing recipe-only Se ogsaa limit is unchanged.
    public const int MaxSelectedIds = BlogRules.MaxBlocks;

    public static bool IsValid(
        string? kind,
        string? search,
        int? excludeArticleId,
        IReadOnlyCollection<int> selectedIds)
    {
        return
            (kind == Recipe || kind == Article) &&
            (search?.Length ?? 0) <= MaxSearchLength &&
            !(search?.Any(char.IsControl) ?? false) &&
            (excludeArticleId is null ||
                excludeArticleId.Value > 0) &&
            selectedIds.Count <= MaxSelectedIds &&
            selectedIds.All(id => id > 0);
    }
}
