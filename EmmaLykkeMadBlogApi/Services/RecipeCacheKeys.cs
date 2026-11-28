namespace EmmaLykkeMadBlog.Services;

// The one place that names the public recipe cache entries, so the admin can clear exactly these.
public static class RecipeCacheKeys
{
    public const string Home = "recipes:home";

    public static string Detail(string slug) => $"recipes:detail:{slug}";
}