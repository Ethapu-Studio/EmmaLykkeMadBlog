using EmmaLykkeMadBlog.DTOs;

namespace EmmaLykkeMadBlog.Services.Interfaces;

public interface IAdminPortraitApiClient
{
    Task<ApiStatus> UploadAsync(
        string accessToken,
        Stream image,
        CancellationToken ct);
}