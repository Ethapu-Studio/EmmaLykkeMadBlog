using System.Globalization;
using System.Net.Http.Json;
using EmmaLykkeMadBlog.Utility.Models;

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

    private const int MaxPrivateSourceBytes =
        200 * 1024 * 1024;

    public async Task<ApiStatus> UploadCroppedAsync(
        string accessToken,
        Stream image,
        ImageCrop crop,
        CancellationToken ct)
    {
        if (crop is null || !crop.IsValid())
            return ApiStatus.Invalid;

        var culture = CultureInfo.InvariantCulture;

        var url =
            "api/admin/portrait/cropped" +
            $"?centerX={Uri.EscapeDataString(crop.CenterX.ToString("R", culture))}" +
            $"&centerY={Uri.EscapeDataString(crop.CenterY.ToString("R", culture))}" +
            $"&zoom={Uri.EscapeDataString(crop.Zoom.ToString("R", culture))}";

        using var request =
            new HttpRequestMessage(
                HttpMethod.Post,
                url);

        request.Headers.Authorization =
            new AuthenticationHeaderValue(
                "Bearer", accessToken);

        request.Content = new StreamContent(image);

        request.Content.Headers.ContentType =
            new MediaTypeHeaderValue(
                "application/octet-stream");

        return await SendCropRequestAsync(
            request, ct);
    }

    public async Task<ApiStatus> RecropAsync(
        string accessToken,
        OwnerPortraitCropRequest request,
        CancellationToken ct)
    {
        if (request is null ||
            request.Revision == Guid.Empty ||
            request.Crop is not { } crop ||
            !crop.IsValid())
        {
            return ApiStatus.Invalid;
        }

        using var message =
            new HttpRequestMessage(
                HttpMethod.Put,
                "api/admin/portrait/crop");

        message.Headers.Authorization =
            new AuthenticationHeaderValue(
                "Bearer", accessToken);

        message.Content = JsonContent.Create(
            request);

        return await SendCropRequestAsync(
            message, ct);
    }

    private async Task<ApiStatus> SendCropRequestAsync(
        HttpRequestMessage request,
        CancellationToken ct)
    {
        try
        {
            using var response =
                await http.SendAsync(
                    request, ct);

            if (response.IsSuccessStatusCode)
                return ApiStatus.Ok;

            return response.StatusCode switch
            {
                HttpStatusCode.Unauthorized or
                HttpStatusCode.Forbidden =>
                    ApiStatus.Denied,

                HttpStatusCode.BadRequest or
                HttpStatusCode.RequestEntityTooLarge or
                HttpStatusCode.Conflict =>
                    ApiStatus.Invalid,

                HttpStatusCode.NotFound =>
                    ApiStatus.NotFound,

                _ => ApiStatus.Unavailable
            };
        }
        catch (Exception ex) when (
            ex is HttpRequestException or IOException ||
            (ex is OperationCanceledException &&
             !ct.IsCancellationRequested))
        {
            logger.LogWarning(
                "Portrait crop request failed: {Error}",
                ex.GetType().Name);

            return ApiStatus.Unavailable;
        }
    }

    public async Task<ApiResponse<OwnerPortraitSourceResponse>>
        GetSourceAsync(
            string accessToken,
            CancellationToken ct)
    {
        using var timeout =
            CancellationTokenSource
                .CreateLinkedTokenSource(ct);

        timeout.CancelAfter(
            TimeSpan.FromSeconds(60));

        var token = timeout.Token;

        try
        {
            using var request =
                new HttpRequestMessage(
                    HttpMethod.Get,
                    "api/admin/portrait/source");

            request.Headers.Authorization =
                new AuthenticationHeaderValue(
                    "Bearer", accessToken);

            request.Headers.Accept.Add(
                new MediaTypeWithQualityHeaderValue(
                    "image/webp"));

            using var response =
                await http.SendAsync(
                    request,
                    HttpCompletionOption.ResponseHeadersRead,
                    token);

            switch (response.StatusCode)
            {
                case HttpStatusCode.NotFound:
                    return new ApiResponse<OwnerPortraitSourceResponse>(
                        ApiStatus.NotFound);

                case HttpStatusCode.Unauthorized:
                case HttpStatusCode.Forbidden:
                    return new ApiResponse<OwnerPortraitSourceResponse>(
                        ApiStatus.Denied);
            }

            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning(
                    "Portrait source request returned status {Status}",
                    (int)response.StatusCode);

                return new ApiResponse<OwnerPortraitSourceResponse>(
                    ApiStatus.Unavailable);
            }

            if (!string.Equals(
                response.Content.Headers.ContentType?.MediaType,
                "image/webp",
                StringComparison.OrdinalIgnoreCase))
            {
                return new ApiResponse<OwnerPortraitSourceResponse>(
                    ApiStatus.Invalid);
            }

            var length =
                response.Content.Headers.ContentLength;

            if (length.HasValue &&
                (length.Value <= 0 ||
                 length.Value > MaxPrivateSourceBytes))
            {
                return new ApiResponse<OwnerPortraitSourceResponse>(
                    ApiStatus.Invalid);
            }

            if (!TryReadCropHeader(
                    response,
                    "X-Crop-Center-X",
                    out var x) ||
                !TryReadCropHeader(
                    response,
                    "X-Crop-Center-Y",
                    out var y) ||
                !TryReadCropHeader(
                    response,
                    "X-Crop-Zoom",
                    out var zoom) ||
                !TryReadRevision(
                    response,
                    out var revision))
            {
                return new ApiResponse<OwnerPortraitSourceResponse>(
                    ApiStatus.Invalid);
            }

            var crop =
                new ImageCrop(x, y, zoom);

            if (!crop.IsValid())
            {
                return new ApiResponse<OwnerPortraitSourceResponse>(
                    ApiStatus.Invalid);
            }

            // Do not increase the normal HTTP client's
            // JSON response buffer.
            await using var stream =
                await response.Content.ReadAsStreamAsync(
                    token);

            byte[] image;

            if (length.HasValue)
            {
                // Allocate only the declared image size.
                image = new byte[(int)length.Value];

                await stream.ReadExactlyAsync(
                    image.AsMemory(),
                    token);

                var extra = new byte[1];

                if (await stream.ReadAsync(
                    extra.AsMemory(),
                    token) != 0)
                {
                    return new ApiResponse<OwnerPortraitSourceResponse>(
                        ApiStatus.Invalid);
                }
            }
            else
            {
                using var buffer =
                    new MemoryStream();

                var chunk = new byte[81920];

                while (true)
                {
                    var read =
                        await stream.ReadAsync(
                            chunk.AsMemory(),
                            token);

                    if (read == 0)
                        break;

                    if (buffer.Length + read >
                        MaxPrivateSourceBytes)
                    {
                        return new ApiResponse<OwnerPortraitSourceResponse>(
                            ApiStatus.Invalid);
                    }

                    await buffer.WriteAsync(
                        chunk.AsMemory(0, read),
                        token);
                }

                image = buffer.ToArray();
            }

            if (image.Length == 0)
            {
                return new ApiResponse<OwnerPortraitSourceResponse>(
                    ApiStatus.Invalid);
            }

            token.ThrowIfCancellationRequested();

            return new ApiResponse<OwnerPortraitSourceResponse>(
                ApiStatus.Ok,
                new OwnerPortraitSourceResponse(
                    image,
                    crop,
                    revision));
        }
        catch (Exception ex) when (
            ex is HttpRequestException or IOException ||
            (ex is OperationCanceledException &&
             !ct.IsCancellationRequested))
        {
            logger.LogWarning(
                "Portrait source request failed: {Error}",
                ex.GetType().Name);

            return new ApiResponse<OwnerPortraitSourceResponse>(
                ApiStatus.Unavailable);
        }
    }

    private static bool TryReadCropHeader(
        HttpResponseMessage response,
        string name,
        out double value)
    {
        value = 0;

        if (!response.Headers.TryGetValues(
            name, out var values))
        {
            return false;
        }

        var entries = values.ToArray();

        return entries.Length == 1 &&
            double.TryParse(
                entries[0],
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out value) &&
            double.IsFinite(value);
    }

    private static bool TryReadRevision(
        HttpResponseMessage response,
        out Guid revision)
    {
        revision = Guid.Empty;

        if (!response.Headers.TryGetValues(
            "X-Portrait-Revision",
            out var values))
        {
            return false;
        }

        var entries = values.ToArray();

        return entries.Length == 1 &&
            Guid.TryParseExact(
                entries[0],
                "D",
                out revision) &&
            revision != Guid.Empty;
    }
}
