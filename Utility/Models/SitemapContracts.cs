namespace EmmaLykkeMadBlog.Utility.Models;

public enum SitemapContentKind
{
    Recipe = 1,
    Article = 2
}

/// <summary>
/// Minimal public sitemap information.
/// Never includes unpublished content or private metadata.
/// </summary>
public sealed record SitemapContentEntry(
    SitemapContentKind Kind,
    string Slug,
    DateTime UpdatedAt);

public sealed record SitemapResponse(
    IReadOnlyList<SitemapContentEntry> Entries);

public static class SitemapRules
{
    // Leave room for static public pages while remaining
    // below the sitemap protocol's 50,000-URL limit.
    public const int MaxContentEntries = 49_900;

    public const int MaxDocumentUrls = 50_000;

    public const int MaxDocumentBytes =
        50 * 1024 * 1024;

    // The lightweight JSON response is explicitly bounded.
    public const int MaxApiResponseBytes =
        32 * 1024 * 1024;
}
