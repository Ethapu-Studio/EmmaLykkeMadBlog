using System.Globalization;
using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;

namespace EmmaLykkeMadBlog.Endpoints;

public static class PortraitEndpoints
{
    // Bound concurrent large source downloads.
    private static readonly SemaphoreSlim SourceGate =
        new(1, 1);

    public static void MapPortraitEndpoints(
        this WebApplication app)
    {
        app.MapPost("/admin/profilbillede", Upload)
            .RequireAuthorization(
                policy => policy.RequireRole("Admin"))
            .RequireRateLimiting("auth")
            .WithMetadata(new RequestSizeLimitAttribute(
                OwnerPortraitSpec.MaxUploadBytes + 65536));

        app.MapGet("/admin/profilbillede/kilde", GetSource)
            .RequireAuthorization(
                policy => policy.RequireRole("Admin"));

        app.MapPost("/admin/profilbillede/beskaer", Recrop)
            .RequireAuthorization(
                policy => policy.RequireRole("Admin"))
            .RequireRateLimiting("auth")
            .WithMetadata(
                new RequestSizeLimitAttribute(65536));
    }

    private static async Task<IResult> Upload(
        [FromForm] IFormFile? image,
        [FromForm] string? centerX,
        [FromForm] string? centerY,
        [FromForm] string? zoom,
        HttpContext http,
        IAdminPortraitApiClient api,
        CancellationToken ct)
    {
        var token =
            await http.GetTokenAsync("access_token");

        if (string.IsNullOrWhiteSpace(token))
            return Results.LocalRedirect(
                "/?auth=required");

        if (image is null ||
            image.Length == 0 ||
            image.Length >
                OwnerPortraitSpec.MaxUploadBytes)
        {
            return Results.LocalRedirect(
                "/?profilbillede=ugyldigt");
        }

        await using var stream =
            image.OpenReadStream();

        ApiStatus status;

        // Preserve the existing upload workflow until
        // the new frontend cropper has been activated.
        if (centerX is null &&
            centerY is null &&
            zoom is null)
        {
            status = await api.UploadAsync(
                token, stream, ct);
        }
        else
        {
            var crop = ParseCrop(
                centerX, centerY, zoom);

            if (crop is null)
            {
                return Results.LocalRedirect(
                    "/?profilbillede=ugyldigt");
            }

            status =
                await api.UploadCroppedAsync(
                    token,
                    stream,
                    crop,
                    ct);
        }

        return RedirectForStatus(status);
    }

    private static async Task GetSource(
        HttpContext http,
        IAdminPortraitApiClient api,
        CancellationToken ct)
    {
        var response = http.Response;

        response.Headers.CacheControl =
            "private, no-store, max-age=0";

        response.Headers.Pragma = "no-cache";

        response.Headers["X-Content-Type-Options"] =
            "nosniff";

        response.Headers["Cross-Origin-Resource-Policy"] =
            "same-origin";

        response.Headers["X-Robots-Tag"] =
            "noindex, nofollow";

        if (string.Equals(
            http.Request.Headers["Sec-Fetch-Site"]
                .ToString(),
            "cross-site",
            StringComparison.OrdinalIgnoreCase))
        {
            response.StatusCode =
                StatusCodes.Status403Forbidden;

            return;
        }

        var token =
            await http.GetTokenAsync("access_token");

        if (string.IsNullOrWhiteSpace(token))
        {
            response.StatusCode =
                StatusCodes.Status401Unauthorized;

            return;
        }

        if (!await SourceGate.WaitAsync(0, ct))
        {
            response.StatusCode =
                StatusCodes.Status429TooManyRequests;

            response.Headers.RetryAfter = "2";

            return;
        }

        try
        {
            var result =
                await api.GetSourceAsync(
                    token, ct);

            if (result.Status != ApiStatus.Ok ||
                result.Value is null)
            {
                response.StatusCode =
                    result.Status switch
                    {
                        ApiStatus.NotFound =>
                            StatusCodes.Status404NotFound,

                        ApiStatus.Denied =>
                            StatusCodes.Status403Forbidden,

                        ApiStatus.Invalid =>
                            StatusCodes.Status400BadRequest,

                        _ =>
                            StatusCodes.Status503ServiceUnavailable
                    };

                return;
            }

            var source = result.Value;

            if (!source.Crop.IsValid() ||
                source.Revision == Guid.Empty ||
                source.Image.Length == 0 ||
                source.Image.Length >
                    200 * 1024 * 1024)
            {
                response.StatusCode =
                    StatusCodes.Status503ServiceUnavailable;

                return;
            }

            var culture =
                CultureInfo.InvariantCulture;

            response.Headers["X-Crop-Center-X"] =
                source.Crop.CenterX.ToString(
                    "R", culture);

            response.Headers["X-Crop-Center-Y"] =
                source.Crop.CenterY.ToString(
                    "R", culture);

            response.Headers["X-Crop-Zoom"] =
                source.Crop.Zoom.ToString(
                    "R", culture);

            response.Headers["X-Portrait-Revision"] =
                source.Revision.ToString("D");

            response.ContentType = "image/webp";

            response.ContentLength =
                source.Image.Length;

            await response.Body.WriteAsync(
                source.Image.AsMemory(), ct);
        }
        finally
        {
            SourceGate.Release();
        }
    }

    private static async Task<IResult> Recrop(
        [FromForm] string? revision,
        [FromForm] string? centerX,
        [FromForm] string? centerY,
        [FromForm] string? zoom,
        HttpContext http,
        IAdminPortraitApiClient api,
        CancellationToken ct)
    {
        var token =
            await http.GetTokenAsync("access_token");

        if (string.IsNullOrWhiteSpace(token))
            return Results.LocalRedirect(
                "/?auth=required");

        var crop = ParseCrop(
            centerX, centerY, zoom);

        if (crop is null ||
            !Guid.TryParseExact(
                revision,
                "D",
                out var parsedRevision) ||
            parsedRevision == Guid.Empty)
        {
            return Results.LocalRedirect(
                "/?profilbillede=ugyldigt");
        }

        var request =
            new OwnerPortraitCropRequest(
                parsedRevision,
                crop);

        var status = await api.RecropAsync(
            token,
            request,
            ct);

        return RedirectForStatus(status);
    }

    private static ImageCrop? ParseCrop(
        string? centerX,
        string? centerY,
        string? zoom)
    {
        var culture =
            CultureInfo.InvariantCulture;

        if (!double.TryParse(
                centerX,
                NumberStyles.Float,
                culture,
                out var x) ||
            !double.TryParse(
                centerY,
                NumberStyles.Float,
                culture,
                out var y) ||
            !double.TryParse(
                zoom,
                NumberStyles.Float,
                culture,
                out var scale))
        {
            return null;
        }

        var crop = new ImageCrop(
            x, y, scale);

        return crop.IsValid()
            ? crop
            : null;
    }

    private static IResult RedirectForStatus(
        ApiStatus status) =>
        Results.LocalRedirect(status switch
        {
            ApiStatus.Ok =>
                "/?profilbillede=gemt",

            ApiStatus.Invalid or ApiStatus.NotFound =>
                "/?profilbillede=ugyldigt",

            ApiStatus.Denied =>
                "/?profilbillede=afvist",

            _ =>
                "/?profilbillede=fejl"
        });
}
