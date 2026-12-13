namespace EmmaLykkeMadBlog.Utility.Models;

/// <summary>
/// Exact dimensions of an approved image output.
/// Thumbnail dimensions preserve the main composition.
/// </summary>
public readonly record struct ImageCropDimensions(
    int Width,
    int Height,
    int ThumbnailWidth,
    int ThumbnailHeight);

/// <summary>
/// Shared image formats and resource limits for recipe
/// photographs, owner portraits and blog photographs.
/// </summary>
public static class ImageCropSpec
{
    public const int MaxUploadBytes =
        50 * 1024 * 1024;

    public const long MaxSourcePixels =
        100_000_000;

    public const int MaxWebpDimension =
        16383;

    // Retained sources are internally re-encoded.
    // They can be larger than the original upload.
    public const long MaxStoredSourceBytes =
        200L * 1024 * 1024;

    public const int ThumbnailLongestSide = 640;

    // 4:3 landscape.
    public const int LandscapeWidth = 1600;
    public const int LandscapeHeight = 1200;

    public const int LandscapeThumbnailWidth =
        ThumbnailLongestSide;

    public const int LandscapeThumbnailHeight =
        ThumbnailLongestSide * LandscapeHeight /
        LandscapeWidth;

    // 16:9 wide.
    public const int WideWidth = 1600;
    public const int WideHeight = 900;

    public const int WideThumbnailWidth =
        ThumbnailLongestSide;

    public const int WideThumbnailHeight =
        ThumbnailLongestSide * WideHeight /
        WideWidth;

    // 1:1 square.
    public const int SquareWidth = 1600;
    public const int SquareHeight = 1600;

    public const int SquareThumbnailWidth =
        ThumbnailLongestSide;

    public const int SquareThumbnailHeight =
        ThumbnailLongestSide;

    // 4:5 portrait.
    public const int PortraitWidth = 1200;
    public const int PortraitHeight = 1500;

    public const int PortraitThumbnailWidth =
        ThumbnailLongestSide * PortraitWidth /
        PortraitHeight;

    public const int PortraitThumbnailHeight =
        ThumbnailLongestSide;

    public static bool IsSupported(
        ImageCropFormat format) =>
        format is
            ImageCropFormat.Landscape or
            ImageCropFormat.Wide or
            ImageCropFormat.Square or
            ImageCropFormat.Portrait;

    public static ImageCropDimensions GetDimensions(
        ImageCropFormat format) =>
        format switch
        {
            ImageCropFormat.Landscape => new(
                LandscapeWidth,
                LandscapeHeight,
                LandscapeThumbnailWidth,
                LandscapeThumbnailHeight),

            ImageCropFormat.Wide => new(
                WideWidth,
                WideHeight,
                WideThumbnailWidth,
                WideThumbnailHeight),

            ImageCropFormat.Square => new(
                SquareWidth,
                SquareHeight,
                SquareThumbnailWidth,
                SquareThumbnailHeight),

            ImageCropFormat.Portrait => new(
                PortraitWidth,
                PortraitHeight,
                PortraitThumbnailWidth,
                PortraitThumbnailHeight),

            _ => throw new ArgumentOutOfRangeException(
                nameof(format))
        };

    /// <summary>
    /// Checks source dimensions before expensive
    /// decoding or crop processing.
    /// </summary>
    public static bool ValidSourceDimensions(
        int width,
        int height) =>
        width > 0 &&
        height > 0 &&
        width <= MaxWebpDimension &&
        height <= MaxWebpDimension &&
        (long)width * height <= MaxSourcePixels;
}
