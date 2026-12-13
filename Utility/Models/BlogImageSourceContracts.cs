namespace EmmaLykkeMadBlog.Utility.Models;

/// <summary>
/// Describes a privately retained blog photograph.
/// Does not expose a physical file path.
/// </summary>
public sealed record AdminBlogImageSourceResponse(
    Guid Id,
    int Width,
    int Height,
    DateTime CreatedAt);

public sealed record AdminBlogImageLibraryResponse(
    IReadOnlyList<AdminBlogImageSourceResponse> Items,
    int TotalCount,
    int Page,
    int PageSize,
    int TotalPages);

public static class BlogImageLibraryRules
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 50;
    public const int MaxPage = 10000;
}
