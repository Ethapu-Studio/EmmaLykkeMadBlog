using EmmaLykkeMadBlog.DTOs;

namespace EmmaLykkeMadBlog.Services.Interfaces;

public interface IImageProcessor
{
    // Checks an upload and turns it into the two standard images. Anything doubtful becomes an error code.
    Task<ImageProcessResult> ProcessAsync(byte[] bytes, CancellationToken ct);

    Task<byte[]?> ProcessPortraitAsync(
        byte[] bytes, CancellationToken ct);
}