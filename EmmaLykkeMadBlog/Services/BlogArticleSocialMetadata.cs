using System.Globalization;
using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Services;

/// <summary>
/// Social sharing metadata derived only from public,
/// published article information.
/// </summary>
public sealed record BlogArticleSocialMetadata(
    string CanonicalUrl,
    string PublishedTime,
    string ModifiedTime,
    string? ImageUrl,
    string? ImageAlt,
    int? ImageWidth,
    int? ImageHeight)
{
    public static BlogArticleSocialMetadata? From(
        BlogArticleDetailResponse detail)
    {
        ArgumentNullException.ThrowIfNull(detail);

        var article = detail.Article;

        var canonical =
            PublicWebsiteUrls.Article(article.Slug);

        if (canonical is null)
            return null;

        string? imageUrl = null;
        string? imageAlt = null;
        int? imageWidth = null;
        int? imageHeight = null;

        if (article.CoverImage is { } cover &&
            Enum.IsDefined(cover.Format))
        {
            imageUrl = PublicWebsiteUrls.PublishedBlogImage(
                cover.ImagePath);

            if (imageUrl is not null)
            {
                imageAlt = string.IsNullOrWhiteSpace(cover.ImageAlt)
                    ? null
                    : cover.ImageAlt.Trim();

                var dimensions =
                    BlogImageSpec.GetDimensions(cover.Format);

                imageWidth = dimensions.Width;
                imageHeight = dimensions.Height;
            }
        }

        return new BlogArticleSocialMetadata(
            canonical,
            Timestamp(article.PublishedAt),
            Timestamp(article.UpdatedAt),
            imageUrl,
            imageAlt,
            imageWidth,
            imageHeight);
    }

    private static string Timestamp(DateTime value)
    {
        // Persisted publication timestamps use UTC.
        var utc = value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
        };

        return utc.ToString(
            "O",
            CultureInfo.InvariantCulture);
    }
}
