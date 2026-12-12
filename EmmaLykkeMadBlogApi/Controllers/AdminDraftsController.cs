using System.Security.Claims;
using EmmaLykkeMadBlog.Infrastructure;
using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace EmmaLykkeMadBlog.Controllers;

// Drafts are private administration data.
[ApiController]
[Authorize(Policy = AppPolicies.AdminOnly)]
[EnableRateLimiting("admin")]
[Route("api/admin/drafts")]
[ResponseCache(
    NoStore = true,
    Location = ResponseCacheLocation.None)]
public sealed class AdminDraftsController(
    IAdminDraftService drafts) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<AdminDraftListResponse>>
        List(
            CancellationToken ct,
            [FromQuery] string? kind = null,
            [FromQuery] string? search = null,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize =
                AdminDraftRules.DefaultPageSize)
    {
        if (!Guid.TryParse(
                User.FindFirstValue(
                    ClaimTypes.NameIdentifier),
                out var adminId) ||
            adminId == Guid.Empty)
        {
            return Unauthorized();
        }

        if (!AdminDraftRules.Valid(
            kind, search, page, pageSize))
        {
            return BadRequest(new
            {
                code = "invalid"
            });
        }

        return Ok(
            await drafts.GetDraftsAsync(
                kind,
                search,
                page,
                pageSize,
                ct));
    }
}
