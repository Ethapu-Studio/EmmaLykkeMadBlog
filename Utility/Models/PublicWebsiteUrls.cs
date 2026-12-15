using System.Text.RegularExpressions;

namespace EmmaLykkeMadBlog.Utility.Models;

/// <summary>
/// Authoritative production website addresses.
/// Never derives public URLs from incoming HTTP headers.
/// </summary>
public static partial class PublicWebsiteUrls
{
    public const string Origin = "https://emmalykke.dk";

    public const string Blog = Origin + "/blog";

    public const string Recipes = Origin + "/opskrifter";

    public const string Sitemap = Origin + "/sitemap.xml";

    /// <summary>
    /// A category page is only offered to search engines, and listed in the
    /// sitemap, once it holds at least this many recipes.
    /// </summary>
    public const int MinRecipesForIndexableCategory = 3;

    /// <summary>
    /// Public address of the recipe list, optionally for one category.
    /// Returns null when the category is not a valid slug.
    /// Sorting and paging are deliberately not part of this address.
    /// </summary>
    public static string? RecipeListing(string? category)
    {
        if (string.IsNullOrEmpty(category))
            return Recipes;

        return IsValidSlug(category)
            ? Recipes + "?kategori=" + Uri.EscapeDataString(category)
            : null;
    }

    public static string? Recipe(string? slug) =>
        IsValidSlug(slug)
            ? Origin + "/opskrift/" + Uri.EscapeDataString(slug!)
            : null;

    [GeneratedRegex(
        @"\A[a-z0-9]+(?:-[a-z0-9]+)*\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex SlugPattern();

    public static bool IsValidSlug(string? slug) =>
        !string.IsNullOrEmpty(slug) &&
        slug.Length <= BlogRules.MaxTitleLength &&
        SlugPattern().IsMatch(slug);

    public static string? Article(string? slug) =>
        IsValidSlug(slug)
            ? Blog + "/" + Uri.EscapeDataString(slug!)
            : null;

    public static string? PublishedBlogImage(string? imagePath)
    {
        var relative = BlogMediaUrls.Main(imagePath);

        return relative is null
            ? null
            : Origin + relative;
    }

    public static string BlogListing(
        string? category,
        int page)
    {
        if (page < 1)
            throw new ArgumentOutOfRangeException(nameof(page));

        var parameters = new List<string>(2);

        if (IsValidSlug(category))
        {
            parameters.Add(
                "kategori=" + Uri.EscapeDataString(category!));
        }

        if (page > 1)
        {
            parameters.Add(
                "side=" + page.ToString(
                    System.Globalization.CultureInfo.InvariantCulture));
        }

        return parameters.Count == 0
            ? Blog
            : Blog + "?" + string.Join("&", parameters);
    }
}
