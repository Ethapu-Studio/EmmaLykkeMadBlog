using Microsoft.Extensions.Caching.Memory;

namespace EmmaLykkeMadBlog.Services;

// The one place that names the public recipe cache entries, so the admin can clear exactly these.
public static class RecipeCacheKeys
{
    public const string Home = "recipes:home";

    public static string Detail(string slug) => $"recipes:detail:{slug}";

    // The public pages cache a recipe and the front page for a minute. Changes by the admin show at once.
    public static void ForgetRecipe(this IMemoryCache cache, string slug)
    {
        cache.Remove(Detail(slug));
        cache.Remove(Home);
    }
}