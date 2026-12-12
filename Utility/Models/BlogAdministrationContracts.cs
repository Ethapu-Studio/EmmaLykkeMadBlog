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
