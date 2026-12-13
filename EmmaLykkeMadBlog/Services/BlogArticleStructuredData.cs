using System.Text.Encodings.Web;
using System.Text.Json;
using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Services;

/// <summary>
/// Creates JSON-LD exclusively from public article information.
/// Serialized output is safe for an HTML script element.
/// </summary>
public static class BlogArticleStructuredData
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Encoder = JavaScriptEncoder.Default,
        WriteIndented = false
    };

    public static string? Create(
        BlogArticleDetailResponse detail,
        BlogArticleMetadata metadata,
        BlogArticleSocialMetadata? social)
    {
        ArgumentNullException.ThrowIfNull(detail);
        ArgumentNullException.ThrowIfNull(metadata);

        if (social is null)
            return null;

        var article = detail.Article;

        if (string.IsNullOrWhiteSpace(article.Title))
            return null;

        var authorUrl =
            PublicWebsiteUrls.Origin + "/om-kontakt";

        var data = new Dictionary<string, object>
        {
            ["@context"] = "https://schema.org",
            ["@type"] = "BlogPosting",
            ["@id"] = social.CanonicalUrl + "#article",

            ["url"] = social.CanonicalUrl,
            ["headline"] = article.Title.Trim(),

            ["inLanguage"] = "da-DK",
            ["datePublished"] = social.PublishedTime,
            ["dateModified"] = social.ModifiedTime,

            ["mainEntityOfPage"] =
                new Dictionary<string, object>
                {
                    ["@type"] = "WebPage",
                    ["@id"] = social.CanonicalUrl
                },

            ["author"] =
                new Dictionary<string, object>
                {
                    ["@type"] = "Person",
                    ["name"] = "Emma Lykke",
                    ["url"] = authorUrl
                },

            ["isPartOf"] =
                new Dictionary<string, object>
                {
                    ["@type"] = "Blog",
                    ["@id"] = PublicWebsiteUrls.Blog + "#blog",
                    ["url"] = PublicWebsiteUrls.Blog,
                    ["name"] = "Blog – Emma Lykke"
                }
        };

        if (!string.IsNullOrWhiteSpace(metadata.Description))
        {
            data["description"] = metadata.Description;
        }

        if (!string.IsNullOrWhiteSpace(article.CategoryName))
        {
            data["articleSection"] = article.CategoryName.Trim();
        }

        if (social.ImageUrl is { } imageUrl)
        {
            var image = new Dictionary<string, object>
            {
                ["@type"] = "ImageObject",
                ["url"] = imageUrl
            };

            if (social.ImageWidth is > 0)
                image["width"] = social.ImageWidth.Value;

            if (social.ImageHeight is > 0)
                image["height"] = social.ImageHeight.Value;

            data["image"] = image;
        }

        // Do not use UnsafeRelaxedJsonEscaping.
        // The default encoder escapes HTML-sensitive characters,
        // preventing user-entered text from closing a script element.
        var json = JsonSerializer.Serialize(data, JsonOptions);

        // Defense in depth: no literal opening or closing
        // HTML tag characters may appear in the serialized output.
        if (json.Contains('<') || json.Contains('>'))
        {
            throw new InvalidOperationException(
                "Structured data contains unsafe HTML characters.");
        }

        return json;
    }
}
