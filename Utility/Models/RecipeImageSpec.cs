namespace EmmaLykkeMadBlog.Utility.Models;

// What every stored recipe image looks like, and what may be uploaded. One place, used by the API and the pages,
// so every page looks the same whatever was uploaded.
public static class RecipeImageSpec
{
    // The stored images: always these exact sizes, 4:3, centre-cropped, never stretched.
    public const int MainWidth = 1600;
    public const int MainHeight = 1200;
    public const int ThumbWidth = 640;
    public const int ThumbHeight = 480;

    // Limits on an upload.
    public const int MaxUploadBytes = 50 * 1024 * 1024;
    public const int MaxImages = 10;
    public const long MaxSourcePixels = 100_000_000;
    public const double MinAspect = 0.5;
    public const double MaxAspect = 2.0;

    // The small copy sits next to the main image: "name.webp" and "name-640.webp".
    public static string ThumbPath(string mainPath) =>
        mainPath[..^".webp".Length] + $"-{ThumbWidth}.webp";
}