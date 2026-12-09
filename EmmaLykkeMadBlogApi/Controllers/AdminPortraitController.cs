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
    [HttpPost]
    [RequestSizeLimit(OwnerPortraitSpec.MaxUploadBytes)]
    public async Task<IActionResult> Upload(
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
}