namespace EmmaLykkeMadBlog.Utility.Models;

/// <summary>
/// A non-destructive crop expressed in normalized source
/// coordinates, independent of the displayed image size.
/// Zoom 1 represents the largest crop that fills the frame.
/// </summary>
public sealed record ImageCrop(
    double CenterX,
    double CenterY,
    double Zoom)
{
    public const double MinZoom = 1.0;
    public const double MaxZoom = 4.0;

    public static ImageCrop Default { get; } =
        new(0.5, 0.5, 1.0);

    public bool IsValid() =>
        double.IsFinite(CenterX) &&
        double.IsFinite(CenterY) &&
        double.IsFinite(Zoom) &&
        CenterX >= 0.0 &&
        CenterX <= 1.0 &&
        CenterY >= 0.0 &&
        CenterY <= 1.0 &&
        Zoom >= MinZoom &&
        Zoom <= MaxZoom;

    /// <summary>
    /// Checks that the requested crop fits within the source.
    /// Source dimensions must reflect the corrected orientation.
    /// </summary>
    public bool FitsSource(
        int sourceWidth,
        int sourceHeight,
        int outputWidth,
        int outputHeight)
    {
        if (!IsValid() ||
            sourceWidth <= 0 ||
            sourceHeight <= 0 ||
            outputWidth <= 0 ||
            outputHeight <= 0)
        {
            return false;
        }

        var scale = Math.Max(
            outputWidth / (double)sourceWidth,
            outputHeight / (double)sourceHeight
        ) * Zoom;

        var halfWidth =
            outputWidth / (scale * sourceWidth) / 2.0;

        var halfHeight =
            outputHeight / (scale * sourceHeight) / 2.0;

        const double tolerance = 0.000000001;

        return CenterX - halfWidth >= -tolerance &&
               CenterX + halfWidth <= 1.0 + tolerance &&
               CenterY - halfHeight >= -tolerance &&
               CenterY + halfHeight <= 1.0 + tolerance;
    }
}
