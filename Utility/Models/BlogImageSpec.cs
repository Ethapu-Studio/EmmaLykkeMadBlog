namespace EmmaLykkeMadBlog.Utility.Models;

public static class BlogImageSpec
{
    public const int MaxUploadBytes =
        RecipeImageSpec.MaxUploadBytes;

    public const long MaxSourcePixels =
        RecipeImageSpec.MaxSourcePixels;

    public static (int Width, int Height) GetDimensions(
        BlogImageFormat format) =>
        format switch
        {
            BlogImageFormat.Landscape => (
                RecipeImageSpec.MainWidth,
                RecipeImageSpec.MainHeight),

            BlogImageFormat.Wide => (1600, 900),

            BlogImageFormat.Square => (1600, 1600),

            BlogImageFormat.Portrait => (
                OwnerPortraitSpec.Width,
                OwnerPortraitSpec.Height),

            _ => throw new ArgumentOutOfRangeException(
                nameof(format))
        };

    public static (int Width, int Height) GetThumbnailDimensions(
        BlogImageFormat format)
    {
        var (width, height) = GetDimensions(format);

        const int longestSide = 640;

        var scale = longestSide /
            (double)Math.Max(width, height);

        return (
            (int)Math.Round(width * scale),
            (int)Math.Round(height * scale));
    }
}
