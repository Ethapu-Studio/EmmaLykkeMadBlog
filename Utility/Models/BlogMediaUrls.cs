using System.Text.RegularExpressions;

namespace EmmaLykkeMadBlog.Utility.Models;

/// <summary>
/// Converts canonical generated blog image paths into
/// publication-aware frontend URLs.
///
/// This helper deliberately does not support private
/// originals, arbitrary URLs or recipe media paths.
/// Publication authorization remains the responsibility
/// of the public media endpoint.
/// </summary>
public static partial class BlogMediaUrls
{
    public const string StoragePrefix = "blog-rendered/";
    public const string RequestPath = "/blog-media/";

    [GeneratedRegex(
        @"\Ablog-rendered/(?<id>[0-9a-f]{32})\.webp\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex GeneratedPathPattern();

    /// <summary>
    /// Returns whether the supplied value is a canonical
    /// generated main-image storage path.
    /// </summary>
    public static bool IsValid(string? imagePath) =>
        GetIdentifier(imagePath) is not null;

    /// <summary>
    /// Returns the public URL of the main photograph,
    /// or null when the stored path is invalid.
    /// </summary>
    public static string? Main(string? imagePath) =>
        BuildUrl(imagePath, thumbnail: false);

    /// <summary>
    /// Returns the public URL of the generated thumbnail,
    /// or null when the stored path is invalid.
    /// </summary>
    public static string? Thumb(string? imagePath) =>
        BuildUrl(imagePath, thumbnail: true);

    private static string? GetIdentifier(string? imagePath)
    {
        if (imagePath is null ||
            imagePath.Length != StoragePrefix.Length + 32 + 5)
        {
            return null;
        }

        var match = GeneratedPathPattern().Match(imagePath);

        return match.Success
            ? match.Groups["id"].Value
            : null;
    }

    private static string? BuildUrl(
        string? imagePath,
        bool thumbnail)
    {
        var id = GetIdentifier(imagePath);

        if (id is null)
            return null;

        return RequestPath + id +
            (thumbnail ? "-640.webp" : ".webp");
    }
}
