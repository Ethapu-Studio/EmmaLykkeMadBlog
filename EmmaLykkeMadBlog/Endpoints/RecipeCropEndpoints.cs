using System.Globalization;
using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Services.Interfaces;
using Microsoft.AspNetCore.Authentication;

namespace EmmaLykkeMadBlog.Endpoints;

public static class RecipeCropEndpoints
{
    // Bound concurrent source retrievals because full
    // photographs can require substantial memory.
    private static readonly SemaphoreSlim SourceGate =
        new(1, 1);

    public static void MapRecipeCropEndpoints(
        this WebApplication app)
    {
        app.MapGet(
            "/admin/opskrift/{slug}/billeder/{imageId:int}/kilde",
            GetSource)
            .RequireAuthorization(
                policy => policy.RequireRole("Admin"));
    }

    private static async Task GetSource(
        string slug,
        int imageId,
        HttpContext http,
        IAdminRecipeApiClient api,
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

        if (imageId <= 0 ||
            string.IsNullOrWhiteSpace(slug) ||
            slug.Length > 500)
        {
            response.StatusCode =
                StatusCodes.Status404NotFound;

            return;
        }

        // Reject cross-site browser requests.
        if (string.Equals(
            http.Request.Headers["Sec-Fetch-Site"].ToString(),
            "cross-site",
            StringComparison.OrdinalIgnoreCase))
        {
            response.StatusCode =
                StatusCodes.Status403Forbidden;

            return;
        }

        var token = await http.GetTokenAsync("access_token");

        if (string.IsNullOrWhiteSpace(token))
        {
            response.StatusCode =
                StatusCodes.Status401Unauthorized;

            return;
        }

        // Do not queue unbounded numbers of large image requests.
        if (!await SourceGate.WaitAsync(0, ct))
        {
            response.StatusCode =
                StatusCodes.Status429TooManyRequests;

            response.Headers.RetryAfter = "2";

            return;
        }

        try
        {
            var result = await api.GetImageSourceAsync(
                token, slug, imageId, ct);

            if (result.Status != ApiStatus.Ok ||
                result.Value is null)
            {
                response.StatusCode = result.Status switch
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
                source.Image.Length == 0)
            {
                response.StatusCode =
                    StatusCodes.Status503ServiceUnavailable;

                return;
            }

            var culture = CultureInfo.InvariantCulture;

            response.Headers["X-Crop-Center-X"] =
                source.Crop.CenterX.ToString("R", culture);

            response.Headers["X-Crop-Center-Y"] =
                source.Crop.CenterY.ToString("R", culture);

            response.Headers["X-Crop-Zoom"] =
                source.Crop.Zoom.ToString("R", culture);

            response.ContentType = "image/webp";
            response.ContentLength = source.Image.Length;

            await response.Body.WriteAsync(
                source.Image.AsMemory(), ct);
        }
        finally
        {
            SourceGate.Release();
        }
    }
}
