using EmmaLykkeMadBlog.Utility.Models;
using EmmaLykkeMadBlog.DTOs;

namespace EmmaLykkeMadBlog.Services.Interfaces;

public interface IAdminPortraitApiClient
{
    Task<ApiStatus> UploadAsync(
        string accessToken,
        Stream image,
        CancellationToken ct);

    Task<ApiStatus> UploadCroppedAsync(
        string accessToken,
        Stream image,
        ImageCrop crop,
        CancellationToken ct);

    Task<ApiResponse<OwnerPortraitSourceResponse>>
        GetSourceAsync(
            string accessToken,
            CancellationToken ct);

    Task<ApiStatus> RecropAsync(
        string accessToken,
        OwnerPortraitCropRequest request,
        CancellationToken ct);
}
