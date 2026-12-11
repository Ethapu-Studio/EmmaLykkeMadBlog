using System.Globalization;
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
[Route("api/admin/portrait")]
public sealed class AdminPortraitController(
    IImageProcessor processor,
    IMediaStorage media,
    ILogger<AdminPortraitController> logger)
    : ControllerBase
{
    // All portrait operations share this gate, including
    // the existing upload endpoint.
    // Reject overlapping requests instead of retaining
    // multiple large photographs in memory.
    private static readonly SemaphoreSlim
        PortraitOperationGate = new(1, 1);

    [HttpPost]
    [RequestSizeLimit(OwnerPortraitSpec.MaxUploadBytes)]
    public async Task<IActionResult> Upload(
        CancellationToken ct)
    {
        if (!await PortraitOperationGate.WaitAsync(0, ct))
            return StatusCode(429);

        try
        {
            return await UploadLegacyAsync(ct);
        }
        finally
        {
            PortraitOperationGate.Release();
        }
    }

    private async Task<IActionResult> UploadLegacyAsync(
        CancellationToken ct)
    {
        if (Request.ContentLength >
            OwnerPortraitSpec.MaxUploadBytes)
            return StatusCode(413);

        using var buffer = new MemoryStream();

        var chunk = new byte[81920];

        while (true)
        {
            var read = await Request.Body.ReadAsync(
                chunk.AsMemory(), ct);

            if (read == 0)
                break;

            if (buffer.Length + read >
                OwnerPortraitSpec.MaxUploadBytes)
                return StatusCode(413);

            await buffer.WriteAsync(
                chunk.AsMemory(0, read), ct);
        }

        if (buffer.Length == 0)
            return BadRequest(new
            {
                code = "invalid_image"
            });

        var portrait = await processor.ProcessPortraitAsync(
            buffer.ToArray(), ct);

        if (portrait is null)
            return BadRequest(new
            {
                code = "invalid_image"
            });

        await media.SaveOwnerPortraitAsync(portrait, ct);

        logger.LogInformation("Owner portrait updated");

        return NoContent();
    }

    [HttpPost("cropped")]
    [RequestSizeLimit(OwnerPortraitSpec.MaxUploadBytes)]
    public async Task<IActionResult> UploadCropped(
        [FromQuery] double? centerX,
        [FromQuery] double? centerY,
        [FromQuery] double? zoom,
        CancellationToken ct)
    {
        if (!centerX.HasValue ||
            !centerY.HasValue ||
            !zoom.HasValue)
        {
            return BadRequest(new
            {
                code = "invalid_crop"
            });
        }

        var crop = new ImageCrop(
            centerX.Value,
            centerY.Value,
            zoom.Value);

        if (!crop.IsValid())
        {
            return BadRequest(new
            {
                code = "invalid_crop"
            });
        }

        if (!await PortraitOperationGate.WaitAsync(0, ct))
            return StatusCode(429);

        try
        {
            if (Request.ContentLength >
                OwnerPortraitSpec.MaxUploadBytes)
            {
                return StatusCode(413);
            }

            var bytes = await ReadLimitedAsync(
                Request.Body,
                OwnerPortraitSpec.MaxUploadBytes,
                ct);

            if (bytes is null)
                return StatusCode(413);

            if (bytes.Length == 0)
            {
                return BadRequest(new
                {
                    code = "invalid_image"
                });
            }

            // Sanitize and retain the complete upright
            // photograph, without original metadata.
            var source =
                await processor.ProcessSourceAsync(
                    bytes, ct);

            if (!source.Succeeded)
            {
                return BadRequest(new
                {
                    code = source.ErrorCode ??
                        "invalid_image"
                });
            }

            if (!crop.FitsSource(
                source.Width,
                source.Height,
                OwnerPortraitSpec.Width,
                OwnerPortraitSpec.Height))
            {
                return BadRequest(new
                {
                    code = "invalid_crop"
                });
            }

            // Generate the 4:5 public portrait before
            // modifying any existing stored files.
            var cropped =
                await processor.ProcessCropAsync(
                    source.Image!,
                    crop,
                    true,
                    ct);

            if (!cropped.Succeeded)
            {
                return BadRequest(new
                {
                    code = cropped.ErrorCode ??
                        "invalid_crop"
                });
            }

            var sourceId =
                await media.SaveSourceImageAsync(
                    source.Image!, ct);

            // If publication fails, retain the source
            // for safe recovery and later reconciliation.
            // Never delete a possibly referenced source.
            await media.SaveCroppedOwnerPortraitAsync(
                cropped.Main!,
                sourceId,
                crop,
                ct);

            logger.LogInformation(
                "Owner portrait uploaded with retained source");

            return NoContent();
        }
        finally
        {
            PortraitOperationGate.Release();
        }
    }

    [HttpGet("source")]
    public async Task<IActionResult> GetSource(
        CancellationToken ct)
    {
        Response.Headers.CacheControl =
            "private, no-store, max-age=0";

        Response.Headers.Pragma = "no-cache";

        Response.Headers["X-Content-Type-Options"] =
            "nosniff";

        Response.Headers["Cross-Origin-Resource-Policy"] =
            "same-origin";

        Response.Headers["X-Robots-Tag"] =
            "noindex, nofollow";

        if (!await PortraitOperationGate.WaitAsync(0, ct))
            return StatusCode(429);

        try
        {
            var metadata =
                await media.ReadOwnerPortraitMetadataAsync(
                    ct);

            if (metadata is null)
                return NotFound();

            var source =
                await media.ReadSourceImageAsync(
                    metadata.SourceImageId,
                    ct);

            if (source is null ||
                source.Length == 0)
            {
                return NotFound();
            }

            var culture =
                CultureInfo.InvariantCulture;

            Response.Headers["X-Crop-Center-X"] =
                metadata.Crop.CenterX.ToString(
                    "R", culture);

            Response.Headers["X-Crop-Center-Y"] =
                metadata.Crop.CenterY.ToString(
                    "R", culture);

            Response.Headers["X-Crop-Zoom"] =
                metadata.Crop.Zoom.ToString(
                    "R", culture);

            Response.Headers["X-Portrait-Revision"] =
                metadata.Revision.ToString("D");

            Response.ContentType = "image/webp";
            Response.ContentLength = source.Length;

            // Write while holding the operation gate,
            // so another portrait operation cannot
            // begin during this source transfer.
            await Response.Body.WriteAsync(
                source.AsMemory(), ct);

            return new EmptyResult();
        }
        finally
        {
            PortraitOperationGate.Release();
        }
    }

    [HttpPut("crop")]
    [RequestSizeLimit(65536)]
    public async Task<IActionResult> Recrop(
        [FromBody] OwnerPortraitCropRequest request,
        CancellationToken ct)
    {
        if (request is null ||
            request.Revision == Guid.Empty ||
            request.Crop is not { } crop ||
            !crop.IsValid())
        {
            return BadRequest(new
            {
                code = "invalid_crop"
            });
        }

        if (!await PortraitOperationGate.WaitAsync(0, ct))
            return StatusCode(429);

        try
        {
            var metadata =
                await media.ReadOwnerPortraitMetadataAsync(
                    ct);

            if (metadata is null)
                return NotFound();

            if (metadata.Revision != request.Revision)
            {
                return Conflict(new
                {
                    code = "portrait_changed"
                });
            }

            var source =
                await media.ReadSourceImageAsync(
                    metadata.SourceImageId,
                    ct);

            if (source is null ||
                source.Length == 0)
            {
                return NotFound();
            }

            // Always crop the retained full photograph,
            // never the already cropped public image.
            var cropped =
                await processor.ProcessCropAsync(
                    source,
                    crop,
                    true,
                    ct);

            if (!cropped.Succeeded)
            {
                return BadRequest(new
                {
                    code = cropped.ErrorCode ??
                        "invalid_crop"
                });
            }

            await media.SaveCroppedOwnerPortraitAsync(
                cropped.Main!,
                metadata.SourceImageId,
                crop,
                ct);

            logger.LogInformation(
                "Owner portrait crop updated");

            return NoContent();
        }
        finally
        {
            PortraitOperationGate.Release();
        }
    }

    private static async Task<byte[]?> ReadLimitedAsync(
        Stream body,
        int maxBytes,
        CancellationToken ct)
    {
        using var buffer = new MemoryStream();

        var chunk = new byte[81920];

        while (true)
        {
            var read = await body.ReadAsync(
                chunk.AsMemory(), ct);

            if (read == 0)
                break;

            if (buffer.Length + read > maxBytes)
                return null;

            await buffer.WriteAsync(
                chunk.AsMemory(0, read), ct);
        }

        return buffer.ToArray();
    }
}
