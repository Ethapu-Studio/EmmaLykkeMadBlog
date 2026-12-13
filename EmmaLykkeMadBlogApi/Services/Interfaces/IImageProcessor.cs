using EmmaLykkeMadBlog.Utility.Models;
using EmmaLykkeMadBlog.DTOs;

namespace EmmaLykkeMadBlog.Services.Interfaces;

public interface IImageProcessor
{
    // Checks an upload and turns it into the two standard images. Anything doubtful becomes an error code.
    // Retains the complete upright photograph,
    // re-encoded without original file metadata.
    // Generates public images from an upright,
    // privately retained full-frame source.
    // Portraits have no thumbnail.
    Task<CroppedImageProcessResult> ProcessCropAsync(
        byte[] sourceBytes,
        ImageCrop crop,
        bool portrait,
        CancellationToken ct);

    /// <summary>
    /// Generates a cropped WebP image in a supported
    /// output format, with an optional matching thumbnail.
    /// </summary>
    Task<CroppedImageProcessResult> ProcessCropAsync(
        byte[] sourceBytes,
        ImageCrop crop,
        ImageCropFormat format,
        bool includeThumbnail,
        CancellationToken ct);

    Task<SourceImageProcessResult> ProcessSourceAsync(
        byte[] bytes, CancellationToken ct);

    Task<ImageProcessResult> ProcessAsync(byte[] bytes, CancellationToken ct);

    Task<byte[]?> ProcessPortraitAsync(
        byte[] bytes, CancellationToken ct);
}
