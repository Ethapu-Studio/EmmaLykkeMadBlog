namespace EmmaLykkeMadBlog.Utility.Models;

public static class OwnerPortraitSpec
{
    public const ImageCropFormat CropFormat =
        ImageCropFormat.Portrait;

    public const int Width =
        ImageCropSpec.PortraitWidth;

    public const int Height =
        ImageCropSpec.PortraitHeight;

    public const int MaxUploadBytes =
        ImageCropSpec.MaxUploadBytes;

    public const string RelativePath = "owner/portrait.webp";
}
