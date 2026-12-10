using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EmmaLykkeMadBlog.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/website/palette")]
public sealed class WebsiteSettingsController(
    IWebsiteSettingsService settings) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<WebsitePalette>> Get(
        CancellationToken ct)
    {
        return Ok(await settings.GetPaletteAsync(ct));
    }
}
