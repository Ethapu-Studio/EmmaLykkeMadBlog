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
    IAdminDraftService drafts,
    IAdminRecipeService recipes,
    IAdminBlogService blogs) : ControllerBase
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

    [HttpPost("delete")]
    [RequestSizeLimit(65_536)]
    public async Task<IActionResult> DeleteDraft(
        AdminDraftDeleteRequest request,
        CancellationToken ct)
    {
        if (!Guid.TryParse(
                User.FindFirstValue(
                    ClaimTypes.NameIdentifier),
                out var adminId) ||
            adminId == Guid.Empty)
        {
            return Unauthorized();
        }

        if (!AdminDraftDeleteRules.Valid(request))
        {
            return BadRequest(new
            {
                code = "invalid"
            });
        }

        string code;

        if (request.Kind == AdminDraftKinds.Recipe)
        {
            code =
                await recipes.DeleteUnpublishedDraftAsync(
                    adminId,
                    request.Id,
                    request.Slug,
                    request.ExpectedUpdatedAt,
                    ct);
        }
        else
        {
            var result =
                await blogs.DeleteUnpublishedDraftAsync(
                    adminId,
                    request.Id,
                    request.ExpectedUpdatedAt,
                    ct);

            code = result.Code;
        }

        return code switch
        {
            "ok" =>
                NoContent(),

            "denied" =>
                Forbid(),

            "not_found" =>
                NotFound(new { code }),

            "invalid" =>
                BadRequest(new { code }),

            "already_published" or
            "draft_changed" or
            "no_draft" or
            "conflict" =>
                Conflict(new { code }),

            _ => Problem(
                statusCode:
                    StatusCodes.Status500InternalServerError,
                title:
                    "An unexpected draft deletion error occurred.")
        };
    }
}
