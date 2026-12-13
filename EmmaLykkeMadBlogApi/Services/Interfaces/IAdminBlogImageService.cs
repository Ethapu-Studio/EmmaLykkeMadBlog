using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Services.Interfaces;

public sealed record AdminBlogImageUploadResult(
    string Code,
    AdminBlogImageSourceResponse? Source = null)
{
    public bool Succeeded =>
        Code == "ok" && Source is not null;
}

public sealed record AdminBlogImageReadResult(
    string Code,
    byte[]? Image = null)
{
    public bool Succeeded =>
        Code == "ok" && Image is { Length: > 0 };
}

public interface IAdminBlogImageService
{
    Task<AdminBlogImageUploadResult> UploadAsync(
        Guid adminId,
        Stream body,
        long? contentLength,
        CancellationToken ct);

    Task<AdminBlogImageLibraryResponse> GetLibraryAsync(
        int page,
        int pageSize,
        CancellationToken ct);

    Task<AdminBlogImageReadResult> GetSourceAsync(
        Guid sourceId,
        CancellationToken ct);

    Task<AdminBlogImageReadResult> GetCropPreviewAsync(
        Guid sourceId,
        BlogImageFormat format,
        ImageCrop crop,
        CancellationToken ct);
}
