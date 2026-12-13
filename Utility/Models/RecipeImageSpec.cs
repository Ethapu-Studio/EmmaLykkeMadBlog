namespace EmmaLykkeMadBlog.Utility.Models;

// What every stored recipe image looks like, and what may be uploaded. One place, used by the API and the pages,
// so every page looks the same whatever was uploaded.
public static class RecipeImageSpec
{
    // The stored images: always these exact sizes, 4:3, centre-cropped, never stretched.
    public const ImageCropFormat CropFormat =
        ImageCropFormat.Landscape;

    public const int MainWidth =
        ImageCropSpec.LandscapeWidth;

    public const int MainHeight =
        ImageCropSpec.LandscapeHeight;

    public const int ThumbWidth =
        ImageCropSpec.LandscapeThumbnailWidth;

    public const int ThumbHeight =
        ImageCropSpec.LandscapeThumbnailHeight;

    // Limits on an upload.
    public const int MaxUploadBytes =
        ImageCropSpec.MaxUploadBytes;
    public const int MaxImages = 10;
    public const long MaxSourcePixels =
        ImageCropSpec.MaxSourcePixels;
    public const double MinAspect = 0.5;
    public const double MaxAspect = 2.0;

    // The small copy sits next to the main image: "name.webp" and "name-640.webp".
    public static string ThumbPath(string mainPath) =>
        mainPath[..^".webp".Length] + $"-{ThumbWidth}.webp";
}
