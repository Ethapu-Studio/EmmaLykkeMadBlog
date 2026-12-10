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
[Route("api/admin/website/palette")]
public sealed class AdminWebsiteSettingsController(
    IWebsiteSettingsService settings) : ControllerBase
{
    [HttpPut]
    [RequestSizeLimit(4096)]
    public async Task<IActionResult> Update(
        [FromBody] WebsitePalette palette,
        CancellationToken ct)
    {
        if (!palette.IsValid())
        {
            return BadRequest(new
            {
                code = "invalid_palette"
            });
        }

        if (!await settings.UpdatePaletteAsync(palette, ct))
        {
            return Conflict(new
            {
                code = "palette_conflict"
            });
        }

        return NoContent();
    }
}
