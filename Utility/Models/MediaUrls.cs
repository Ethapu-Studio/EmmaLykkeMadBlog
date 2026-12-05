namespace EmmaLykkeMadBlog.Utility.Models;

// The public address of a stored recipe image. The API only stores the relative path; the frontend serves /media.
public static class MediaUrls
{
    public const string RequestPath = "/media";

    public static string Main(string imagePath) => RequestPath + "/" + imagePath;

    public static string Thumb(string imagePath) => RequestPath + "/" + RecipeImageSpec.ThumbPath(imagePath);
}