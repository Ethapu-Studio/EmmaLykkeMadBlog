using System.Security.Claims;
using EmmaLykkeMadBlog.Infrastructure;
using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace EmmaLykkeMadBlog.Controllers;

[ApiController]
[Authorize(Policy = AppPolicies.AdminOnly)]
[EnableRateLimiting("admin")]
[Route("api/admin/blog/images")]
[ResponseCache(
    NoStore = true,
    Location = ResponseCacheLocation.None)]
public sealed class AdminBlogImagesController(
    IAdminBlogImageService images) : ControllerBase
{
    [HttpPost("sources")]
    [Consumes("application/octet-stream")]
    [RequestSizeLimit(ImageCropSpec.MaxUploadBytes)]
    public async Task<IActionResult> Upload(
        CancellationToken ct)
    {
        ProtectResponse();

        if (!TryGetAdminId(out var adminId))
        {
            return Unauthorized();
        }

        if (!string.Equals(
                Request.ContentType,
                "application/octet-stream",
                StringComparison.OrdinalIgnoreCase))
        {
            return StatusCode(
                StatusCodes.Status415UnsupportedMediaType);
        }

        var result = await images.UploadAsync(
            adminId,
            Request.Body,
            Request.ContentLength,
            ct);

        if (!result.Succeeded)
        {
            return ErrorResponse(result.Code);
        }

        return Ok(result.Source);
    }

    [HttpGet("sources")]
    public async Task<IActionResult> GetLibrary(
        CancellationToken ct,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize =
            BlogImageLibraryRules.DefaultPageSize)
    {
        ProtectResponse();

        if (!TryGetAdminId(out _))
        {
            return Unauthorized();
        }

        if (page < 1 ||
            page > BlogImageLibraryRules.MaxPage ||
            pageSize < 1 ||
            pageSize > BlogImageLibraryRules.MaxPageSize)
        {
            return BadRequest(new
            {
                code = "invalid"
            });
        }

        return Ok(
            await images.GetLibraryAsync(
                page,
                pageSize,
                ct));
    }

    [HttpGet("sources/{sourceId:guid}")]
    public async Task<IActionResult> GetSource(
        Guid sourceId,
        CancellationToken ct)
    {
        ProtectResponse();

        if (!TryGetAdminId(out _))
        {
            return Unauthorized();
        }

        var result =
            await images.GetSourceAsync(
                sourceId,
                ct);

        return ImageResponse(result);
    }

    [HttpGet("sources/{sourceId:guid}/preview")]
    public async Task<IActionResult> GetPreview(
        Guid sourceId,
        [FromQuery] BlogImageFormat format,
        [FromQuery] double centerX,
        [FromQuery] double centerY,
        [FromQuery] double zoom,
        CancellationToken ct)
    {
        ProtectResponse();

        if (!TryGetAdminId(out _))
        {
            return Unauthorized();
        }

        // All crop parameters must be supplied.
        // Do not accept model-binding defaults.
        foreach (var name in new[]
        {
            "format",
            "centerX",
            "centerY",
            "zoom"
        })
        {
            if (!Request.Query.TryGetValue(
                    name,
                    out var values) ||
                values.Count != 1)
            {
                return BadRequest(new
                {
                    code = "invalid_crop"
                });
            }
        }

        var crop = new ImageCrop(
            centerX,
            centerY,
            zoom);

        var result =
            await images.GetCropPreviewAsync(
                sourceId,
                format,
                crop,
                ct);

        return ImageResponse(result);
    }

    private IActionResult ImageResponse(
        AdminBlogImageReadResult result)
    {
        if (!result.Succeeded)
        {
            return ErrorResponse(result.Code);
        }

        return File(
            result.Image!,
            "image/webp");
    }

    private IActionResult ErrorResponse(
        string code)
    {
        var status = code switch
        {
            "denied" =>
                StatusCodes.Status403Forbidden,

            "not_found" or "source_unavailable" =>
                StatusCodes.Status404NotFound,

            "too_large" =>
                StatusCodes.Status413PayloadTooLarge,

            "invalid_image" or
            "invalid_crop" or
            "image_too_large" =>
                StatusCodes.Status400BadRequest,

            "media_busy" =>
                StatusCodes.Status429TooManyRequests,

            _ =>
                StatusCodes.Status503ServiceUnavailable
        };

        if (status ==
            StatusCodes.Status429TooManyRequests)
        {
            Response.Headers.RetryAfter = "2";
        }

        return StatusCode(
            status,
            new { code });
    }

    private bool TryGetAdminId(out Guid adminId) =>
        Guid.TryParse(
            User.FindFirstValue(
                ClaimTypes.NameIdentifier),
            out adminId) &&
        adminId != Guid.Empty;

    private void ProtectResponse()
    {
        Response.Headers.CacheControl =
            "private, no-store, max-age=0";

        Response.Headers.Pragma =
            "no-cache";

        Response.Headers["X-Content-Type-Options"] =
            "nosniff";

        Response.Headers["Cross-Origin-Resource-Policy"] =
            "same-origin";

        Response.Headers["X-Robots-Tag"] =
            "noindex, nofollow";
    }
}
