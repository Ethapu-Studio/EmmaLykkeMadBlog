namespace EmmaLykkeMadBlog.Utility.Models;

public static class AdminDraftKinds
{
    public const string All = "all";
    public const string Recipe = "recipe";
    public const string Blog = "blog";
}

public static class AdminDraftRules
{
    public const int MaxSearchLength = 200;
    public const int MaxPage = 10000;
    public const int MaxPageSize = 50;
    public const int DefaultPageSize = 20;

    public static bool Valid(
        string? kind,
        string? search,
        int page,
        int pageSize) =>
        (kind is null or
            AdminDraftKinds.All or
            AdminDraftKinds.Recipe or
            AdminDraftKinds.Blog) &&
        (search is null ||
            (search.Length <= MaxSearchLength &&
             !search.Any(char.IsControl))) &&
        page >= 1 &&
        page <= MaxPage &&
        pageSize >= 1 &&
        pageSize <= MaxPageSize;
}

public sealed record AdminDraftItemResponse(
    int Id,
    string Kind,
    string Title,
    string Slug,
    DateTime UpdatedAt);

public sealed record AdminDraftListResponse(
    IReadOnlyList<AdminDraftItemResponse> Items,
    int TotalCount,
    int RecipeCount,
    int BlogCount,
    int FilteredCount,
    int Page,
    int PageSize,
    int TotalPages);

public sealed record AdminDraftDeleteRequest(
    int Id,
    string Kind,
    string Slug,
    DateTime ExpectedUpdatedAt);

public static class AdminDraftDeleteRules
{
    public static bool Valid(
        AdminDraftDeleteRequest? request) =>
        request is not null &&
        request.Id > 0 &&
        request.Kind is
            AdminDraftKinds.Recipe or
            AdminDraftKinds.Blog &&
        !string.IsNullOrWhiteSpace(request.Slug) &&
        request.Slug.Length <= 200 &&
        !request.Slug.Any(char.IsControl) &&
        request.ExpectedUpdatedAt != default &&
        request.ExpectedUpdatedAt.Kind ==
            DateTimeKind.Utc;
}
