using System.Net;
using System.Net.Http.Headers;
using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Services.Interfaces;

namespace EmmaLykkeMadBlog.Services;

public sealed class AdminPortraitApiClient(
    HttpClient http,
    ILogger<AdminPortraitApiClient> logger)
    : IAdminPortraitApiClient
{
    public async Task<ApiStatus> UploadAsync(
        string accessToken,
        Stream image,
        CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Post,
                "api/admin/portrait");

            request.Headers.Authorization =
                new AuthenticationHeaderValue(
                    "Bearer", accessToken);

            request.Content = new StreamContent(image);

            request.Content.Headers.ContentType =
                new MediaTypeHeaderValue(
                    "application/octet-stream");

            using var response = await http.SendAsync(
                request, ct);

            if (response.IsSuccessStatusCode)
                return ApiStatus.Ok;

            if (response.StatusCode is
                HttpStatusCode.Unauthorized or
                HttpStatusCode.Forbidden)
                return ApiStatus.Denied;

            if (response.StatusCode is
                HttpStatusCode.BadRequest or
                HttpStatusCode.RequestEntityTooLarge)
                return ApiStatus.Invalid;

            logger.LogWarning(
                "Portrait upload returned status {Status}",
                (int)response.StatusCode);

            return ApiStatus.Unavailable;
        }
        catch (Exception ex) when (
            ex is HttpRequestException ||
            (ex is OperationCanceledException &&
             !ct.IsCancellationRequested))
        {
            logger.LogWarning(
                "Portrait upload failed: {Error}",
                ex.GetType().Name);

            return ApiStatus.Unavailable;
        }
    }
}