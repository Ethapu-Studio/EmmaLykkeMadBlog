using System.Text;
using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Services;

/// <summary>
/// Derives public metadata exclusively from a published
/// article response. No draft or administrator data is used.
/// </summary>
public sealed record BlogArticleMetadata(
    string Title,
    string DocumentTitle,
    string Description)
{
    private const string SiteName = "Emma Lykke";

    public static BlogArticleMetadata From(
        BlogArticleDetailResponse detail)
    {
        ArgumentNullException.ThrowIfNull(detail);

        var title = FirstNonEmpty(
            detail.SeoTitle,
            detail.Article.Title);

        var description = FirstNonEmpty(
            detail.SeoDescription,
            detail.Article.ShortDescription);

        var documentTitle = title.Length == 0
            ? SiteName
            : HasSiteSuffix(title)
                ? title
                : title + " – " + SiteName;

        return new BlogArticleMetadata(
            title,
            documentTitle,
            description);
    }

    private static bool HasSiteSuffix(string title) =>
        title.Equals(
            SiteName,
            StringComparison.OrdinalIgnoreCase) ||
        title.EndsWith(
            " – " + SiteName,
            StringComparison.OrdinalIgnoreCase) ||
        title.EndsWith(
            " - " + SiteName,
            StringComparison.OrdinalIgnoreCase) ||
        title.EndsWith(
            " | " + SiteName,
            StringComparison.OrdinalIgnoreCase);

    private static string FirstNonEmpty(
        string? preferred,
        string? fallback)
    {
        var normalized = Normalize(preferred);

        return normalized.Length > 0
            ? normalized
            : Normalize(fallback);
    }

    // Metadata is ordinary text, not markup.
    // Normalize whitespace and remove control characters.
    // Razor remains responsible for HTML encoding.
    private static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "";

        var result = new StringBuilder(value.Length);
        var pendingSpace = false;

        foreach (var character in value)
        {
            if (char.IsWhiteSpace(character) ||
                char.IsControl(character))
            {
                pendingSpace = result.Length > 0;
                continue;
            }

            if (pendingSpace)
            {
                result.Append(' ');
                pendingSpace = false;
            }

            result.Append(character);
        }

        return result.ToString();
    }
}
