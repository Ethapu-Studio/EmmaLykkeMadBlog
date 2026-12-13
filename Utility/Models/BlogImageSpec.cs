namespace EmmaLykkeMadBlog.Utility.Models;

/// <summary>
/// Blog-specific compatibility layer over the shared
/// image crop specifications.
/// </summary>
public static class BlogImageSpec
{
    public const int MaxUploadBytes =
        ImageCropSpec.MaxUploadBytes;

    public const long MaxSourcePixels =
        ImageCropSpec.MaxSourcePixels;

    /// <summary>
    /// Maps the persisted blog format explicitly to
    /// the universal image format.
    /// </summary>
    public static ImageCropFormat ToCropFormat(
        BlogImageFormat format) =>
        format switch
        {
            BlogImageFormat.Landscape =>
                ImageCropFormat.Landscape,

            BlogImageFormat.Wide =>
                ImageCropFormat.Wide,

            BlogImageFormat.Square =>
                ImageCropFormat.Square,

            BlogImageFormat.Portrait =>
                ImageCropFormat.Portrait,

            _ => throw new ArgumentOutOfRangeException(
                nameof(format))
        };

    public static (int Width, int Height) GetDimensions(
        BlogImageFormat format)
    {
        var dimensions = ImageCropSpec.GetDimensions(
            ToCropFormat(format));

        return (
            dimensions.Width,
            dimensions.Height);
    }

    public static (int Width, int Height) GetThumbnailDimensions(
        BlogImageFormat format)
    {
        var dimensions = ImageCropSpec.GetDimensions(
            ToCropFormat(format));

        return (
            dimensions.ThumbnailWidth,
            dimensions.ThumbnailHeight);
    }
}
