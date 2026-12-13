using EmmaLykkeMadBlog.Repositories.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EmmaLykkeMadBlog.Controllers;

/// <summary>
/// Public, read-only sitemap information.
/// Draft and administrator data are never returned.
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("api/sitemap")]
[ResponseCache(
    NoStore = true,
    Location = ResponseCacheLocation.None)]
public sealed class SitemapController(
    ISitemapRepository repository,
    ILogger<SitemapController> logger) : ControllerBase
{
    // Avoid unlimited concurrent full sitemap projections.
    // Reject excess requests rather than queueing them.
    private static readonly SemaphoreSlim ReadGate =
        new(2, 2);

    [HttpGet]
    public async Task<ActionResult<SitemapResponse>>
        Get(CancellationToken ct)
    {
        Response.Headers["Cache-Control"] =
            "no-store, max-age=0";

        // The JSON API itself is not a search result page.
        Response.Headers["X-Robots-Tag"] =
            "noindex, nofollow";

        if (!await ReadGate.WaitAsync(0, ct))
        {
            Response.Headers["Retry-After"] = "30";

            return StatusCode(
                StatusCodes.Status503ServiceUnavailable,
                new { code = "sitemap_unavailable" });
        }

        try
        {
            var entries =
                await repository.GetPublishedEntriesAsync(ct);

            if (entries is null)
            {
                logger.LogWarning(
                    "Sitemap generation exceeded capacity or encountered invalid public identifiers");

                Response.Headers["Retry-After"] = "300";

                return StatusCode(
                    StatusCodes.Status503ServiceUnavailable,
                    new { code = "sitemap_unavailable" });
            }

            return Ok(new SitemapResponse(entries));
        }
        finally
        {
            ReadGate.Release();
        }
    }
}
