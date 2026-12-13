using EmmaLykkeMadBlog.Infrastructure;
using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EmmaLykkeMadBlog.Controllers;

/// <summary>
/// Delivers generated blog photographs only while they
/// belong to a currently published article revision.
///
/// Retained source photographs are never exposed here.
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("api/blog-media")]
[ResponseCache(
    NoStore = true,
    Location = ResponseCacheLocation.None)]
public sealed class BlogMediaController(
    EmmaLykkeMadDbContext db,
    IMediaStorage media,
    ILogger<BlogMediaController> logger)
    : ControllerBase
{
    // Bound simultaneous image buffering.
    // Reject excess requests rather than create
    // an unbounded in-memory queue.
    private static readonly SemaphoreSlim ReadGate =
        new(8, 8);

    [HttpGet("{imageId}")]
    public async Task<IActionResult> GetImageAsync(
        string imageId,
        CancellationToken ct)
    {
        Response.Headers["Cache-Control"] =
            "no-store, max-age=0";

        Response.Headers["X-Content-Type-Options"] =
            "nosniff";

        Response.Headers["Cross-Origin-Resource-Policy"] =
            "same-origin";

        Response.Headers["Accept-Ranges"] =
            "none";

        if (!TryParseImageId(
            imageId,
            out var identifier,
            out var thumbnail))
        {
            return NotFound();
        }

        // Reconstruct the path from an allowlisted
        // identifier. Never use a caller-supplied path.
        var path =
            "blog-rendered/" +
            identifier +
            ".webp";

        // Fast, non-tracking authorization query.
        //
        // Both revision state and article publication
        // state are checked. Draft-only references
        // never authorize public media access.
        var published =
            await IsPublishedImageAsync(path, ct);

        if (!published)
            return NotFound();

        if (!await ReadGate.WaitAsync(0, ct))
        {
            Response.Headers["Retry-After"] = "2";

            return StatusCode(
                StatusCodes.Status429TooManyRequests);
        }

        try
        {
            var bytes =
                await media.ReadBlogRenderedImageAsync(
                    path,
                    thumbnail,
                    ct);

            if (bytes is null)
                return NotFound();

            // Recheck after file retrieval to narrow
            // the race with a concurrent unpublication.
            if (!await IsPublishedImageAsync(path, ct))
                return NotFound();

            // Write directly so that the semaphore is
            // retained until response writing completes.
            Response.StatusCode =
                StatusCodes.Status200OK;

            Response.ContentType = "image/webp";
            Response.ContentLength = bytes.LongLength;

            await Response.Body.WriteAsync(
                bytes.AsMemory(),
                ct);

            await Response.Body.FlushAsync(ct);

            return new EmptyResult();
        }
        catch (OperationCanceledException)
            when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (
            ex is IOException or
            UnauthorizedAccessException or
            InvalidOperationException or
            ArgumentException)
        {
            logger.LogWarning(
                "Blog media delivery failed: {ErrorType}",
                ex.GetType().Name);

            if (Response.HasStarted)
            {
                HttpContext.Abort();

                return new EmptyResult();
            }

            Response.ContentLength = null;
            Response.ContentType = null;

            return StatusCode(
                StatusCodes.Status503ServiceUnavailable);
        }
        finally
        {
            ReadGate.Release();
        }
    }

    private Task<bool> IsPublishedImageAsync(
        string path,
        CancellationToken ct) =>
        db.BlogImage
            .AsNoTracking()
            .AnyAsync(
                image =>
                    image.ImagePath == path &&
                    image.Revision.State ==
                        BlogRevisionState.Published &&
                    image.Revision.Article.PublishedAt != null,
                ct);

    private static bool TryParseImageId(
        string value,
        out string identifier,
        out bool thumbnail)
    {
        identifier = "";
        thumbnail = false;

        if (string.IsNullOrEmpty(value))
            return false;

        if (value.EndsWith(
                "-640.webp",
                StringComparison.Ordinal))
        {
            thumbnail = true;

            identifier = value[..^9];
        }
        else if (value.EndsWith(
                ".webp",
                StringComparison.Ordinal))
        {
            identifier = value[..^5];
        }
        else
        {
            return false;
        }

        if (identifier.Length != 32)
            return false;

        foreach (var character in identifier)
        {
            if (character is not (
                (>= '0' and <= '9') or
                (>= 'a' and <= 'f')))
            {
                return false;
            }
        }

        return true;
    }
}
