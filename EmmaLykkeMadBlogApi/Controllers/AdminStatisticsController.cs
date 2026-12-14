using EmmaLykkeMadBlog.Infrastructure;
using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace EmmaLykkeMadBlog.Controllers;

// Class-level protection: administrator only, rate limited, never cached.
[ApiController]
[Authorize(Policy = AppPolicies.AdminOnly)]
[EnableRateLimiting("admin")]
[Route("api/admin/statistics")]
[ResponseCache(
    NoStore = true,
    Location = ResponseCacheLocation.None)]
public sealed class AdminStatisticsController(IAdminStatisticsService statistics) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<AdminStatisticsResponse>> Get(
        CancellationToken ct,
        [FromQuery] int days = 30)
    {
        var response = await statistics.GetAsync(days, ct);

        return response is null
            ? BadRequest(new { code = "invalid_period" })
            : Ok(response);
    }
}
