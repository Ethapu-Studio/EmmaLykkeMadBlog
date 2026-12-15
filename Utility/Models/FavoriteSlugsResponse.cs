namespace EmmaLykkeMadBlog.Utility.Models;

// The slugs of the signed-in user's favorite recipes that are published right now.
public record FavoriteSlugsResponse(IReadOnlyList<string> Slugs);
