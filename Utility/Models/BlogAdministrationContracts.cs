namespace EmmaLykkeMadBlog.Utility.Models;

public sealed record AdminBlogCreateRequest(string? Title);

public sealed record AdminBlogArticleListResponse(
    IReadOnlyList<AdminBlogArticleSummary> Items,
    int TotalCount,
    int Page,
    int PageSize,
    int TotalPages);
