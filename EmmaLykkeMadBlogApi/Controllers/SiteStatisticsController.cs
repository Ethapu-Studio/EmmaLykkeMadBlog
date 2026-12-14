using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EmmaLykkeMadBlog.Controllers;

// Called by the frontend server with counted numbers. Never receives addresses, user agent text or visitor values.
[ApiController]
[AllowAnonymous]
[Route("api/statistics")]
[ResponseCache(
    NoStore = true,
    Location = ResponseCacheLocation.None)]
public sealed class SiteStatisticsController(ISiteStatisticsService statistics) : ControllerBase
{
    private const int BatchLimit = 16_384;

    [HttpPost("site-visits")]
    [RequestSizeLimit(BatchLimit)]
    public async Task<IActionResult> AddSiteVisits(
        [FromBody] SiteStatisticsBatchRequest request,
        CancellationToken ct) =>
        await statistics.AddBatchAsync(request, ct)
            ? NoContent()
            : BadRequest(new { code = "invalid_statistics_batch" });
}
