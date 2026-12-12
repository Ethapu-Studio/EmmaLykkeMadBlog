using System.Security.Claims;
using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Infrastructure;
using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace EmmaLykkeMadBlog.Controllers;

// Class-level protection applies to every administration action.
[ApiController]
[Authorize(Policy = AppPolicies.AdminOnly)]
[EnableRateLimiting("admin")]
[Route("api/admin/blog")]
[ResponseCache(
    NoStore = true,
    Location = ResponseCacheLocation.None)]
public sealed class AdminBlogController(
    IAdminBlogService blog) : ControllerBase
{
    private const int SmallJsonLimit = 65_536;
    private const int MaxPage = 10000;
    private const int MaxPageSize = 100;

    // ---------- Article administration ----------

    [HttpGet]
    public async Task<ActionResult<AdminBlogArticleListResponse>>
        List(
            CancellationToken ct,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 25)
    {
        if (!TryGetAdminId(out _))
            return Unauthorized();

        if (page < 1 ||
            page > MaxPage ||
            pageSize < 1 ||
            pageSize > MaxPageSize)
        {
            return BadRequest(new
            {
                code = "invalid_paging"
            });
        }

        return Ok(
            await blog.GetArticlesAsync(
                page,
                pageSize,
                ct));
    }

    [HttpPost]
    [RequestSizeLimit(SmallJsonLimit)]
    public async Task<IActionResult> Create(
        AdminBlogCreateRequest request,
        CancellationToken ct)
    {
        if (!TryGetAdminId(out var adminId))
            return Unauthorized();

        var result =
            await blog.CreateArticleAsync(
                adminId,
                request,
                ct);

        if (result.Succeeded &&
            result.Article is { } article)
        {
            return CreatedAtAction(
                nameof(GetDraft),
                new { id = article.Id },
                article);
        }

        return ManagementResponse(result);
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<AdminBlogEditResponse>>
        GetDraft(
            int id,
            CancellationToken ct)
    {
        if (!TryGetAdminId(out _))
            return Unauthorized();

        if (id <= 0)
            return NotFound();

        var article =
            await blog.GetDraftAsync(id, ct);

        return article is null
            ? NotFound()
            : Ok(article);
    }

    [HttpPut("{id:int}/draft")]
    [RequestSizeLimit(BlogRules.JsonBodyLimit)]
    public async Task<IActionResult> SaveDraft(
        int id,
        AdminBlogDraftRequest request,
        CancellationToken ct)
    {
        if (!TryGetAdminId(out var adminId))
            return Unauthorized();

        if (id <= 0)
            return NotFound();

        return DraftResponse(
            await blog.SaveDraftAsync(
                adminId,
                id,
                request,
                ct));
    }

    // ---------- Atomic article save ----------

    [HttpPost("save")]
    [RequestSizeLimit(BlogRules.JsonBodyLimit)]
    public async Task<IActionResult> SaveArticle(
        AdminBlogAtomicSaveRequest request,
        CancellationToken ct)
    {
        if (!TryGetAdminId(out var adminId))
        {
            return Unauthorized();
        }

        return DraftResponse(
            await blog.SaveArticleAsync(
                adminId,
                request,
                ct));
    }

    // ---------- Publication lifecycle ----------

    [HttpPost("{id:int}/publish")]
    [RequestSizeLimit(SmallJsonLimit)]
    public async Task<IActionResult> Publish(
        int id,
        AdminBlogPublishRequest request,
        CancellationToken ct)
    {
        if (!TryGetAdminId(out var adminId))
            return Unauthorized();

        if (id <= 0)
            return NotFound();

        return DraftResponse(
            await blog.PublishAsync(
                adminId,
                id,
                request.Version,
                ct));
    }

    [HttpPost("{id:int}/unpublish")]
    [RequestSizeLimit(SmallJsonLimit)]
    public async Task<IActionResult> Unpublish(
        int id,
        AdminBlogPublishRequest request,
        CancellationToken ct)
    {
        if (!TryGetAdminId(out var adminId))
            return Unauthorized();

        if (id <= 0)
            return NotFound();

        return DraftResponse(
            await blog.UnpublishAsync(
                adminId,
                id,
                request.Version,
                ct));
    }

    [HttpPost("{id:int}/discard-draft")]
    [RequestSizeLimit(SmallJsonLimit)]
    public async Task<IActionResult> DiscardDraft(
        int id,
        AdminBlogPublishRequest request,
        CancellationToken ct)
    {
        if (!TryGetAdminId(out var adminId))
            return Unauthorized();

        if (id <= 0)
            return NotFound();

        return DraftResponse(
            await blog.DiscardDraftAsync(
                adminId,
                id,
                request.Version,
                ct));
    }

    // POST is intentional here: the operation requires
    // a request body containing the concurrency version.
    [HttpPost("{id:int}/delete")]
    [RequestSizeLimit(SmallJsonLimit)]
    public async Task<IActionResult> DeleteArticle(
        int id,
        AdminBlogPublishRequest request,
        CancellationToken ct)
    {
        if (!TryGetAdminId(out var adminId))
            return Unauthorized();

        if (id <= 0)
            return NotFound();

        return DraftResponse(
            await blog.DeleteArticleAsync(
                adminId,
                id,
                request.Version,
                ct));
    }

    [HttpPut("{id:int}/featured")]
    [RequestSizeLimit(SmallJsonLimit)]
    public async Task<IActionResult> SetFeatured(
        int id,
        AdminBlogFeatureRequest request,
        CancellationToken ct)
    {
        if (!TryGetAdminId(out var adminId))
            return Unauthorized();

        if (id <= 0)
            return NotFound();

        return ManagementResponse(
            await blog.SetFeaturedAsync(
                adminId,
                id,
                request.IsFeatured,
                ct));
    }

    // ---------- Categories ----------

    [HttpGet("categories")]
    public async Task<
        ActionResult<IReadOnlyList<AdminBlogCategoryResponse>>>
        Categories(CancellationToken ct)
    {
        if (!TryGetAdminId(out _))
            return Unauthorized();

        return Ok(
            await blog.GetCategoriesAsync(ct));
    }

    [HttpPost("categories")]
    [RequestSizeLimit(SmallJsonLimit)]
    public async Task<IActionResult> CreateCategory(
        AdminBlogCategoryRequest request,
        CancellationToken ct)
    {
        if (!TryGetAdminId(out var adminId))
            return Unauthorized();

        return ManagementResponse(
            await blog.CreateCategoryAsync(
                adminId,
                request.Name,
                ct));
    }

    [HttpPut("categories/{id:int}")]
    [RequestSizeLimit(SmallJsonLimit)]
    public async Task<IActionResult> RenameCategory(
        int id,
        AdminBlogCategoryRequest request,
        CancellationToken ct)
    {
        if (!TryGetAdminId(out var adminId))
            return Unauthorized();

        if (id <= 0)
            return NotFound();

        return ManagementResponse(
            await blog.RenameCategoryAsync(
                adminId,
                id,
                request.Name,
                ct));
    }

    [HttpDelete("categories/{id:int}")]
    public async Task<IActionResult> DeleteCategory(
        int id,
        CancellationToken ct)
    {
        if (!TryGetAdminId(out var adminId))
            return Unauthorized();

        if (id <= 0)
            return NotFound();

        return ManagementResponse(
            await blog.DeleteCategoryAsync(
                adminId,
                id,
                ct));
    }

    [HttpPut("categories/order")]
    [RequestSizeLimit(SmallJsonLimit)]
    public async Task<IActionResult> ReorderCategories(
        AdminCategoryOrderRequest request,
        CancellationToken ct)
    {
        if (!TryGetAdminId(out var adminId))
            return Unauthorized();

        return ManagementResponse(
            await blog.ReorderCategoriesAsync(
                adminId,
                request,
                ct));
    }

    // ---------- Response helpers ----------

    private bool TryGetAdminId(out Guid adminId) =>
        Guid.TryParse(
            User.FindFirstValue(
                ClaimTypes.NameIdentifier),
            out adminId) &&
        adminId != Guid.Empty;

    private IActionResult ManagementResponse(
        AdminBlogResult result)
    {
        if (result.Succeeded)
        {
            return result.Article is { } article
                ? Ok(article)
                : NoContent();
        }

        var error = new
        {
            code = result.Code
        };

        return result.Code switch
        {
            "denied" =>
                Forbid(),

            "not_found" =>
                NotFound(error),

            "invalid_name" or
            "invalid_title" or
            "invalid_order" =>
                BadRequest(error),

            "duplicate_name" or
            "category_in_use" or
            "order_changed" or
            "not_published" or
            "conflict" =>
                Conflict(error),

            _ => Problem(
                statusCode:
                    StatusCodes.Status500InternalServerError,
                title:
                    "An unexpected blog management error occurred.")
        };
    }

    private IActionResult DraftResponse(
        AdminBlogDraftResult result)
    {
        if (result.Succeeded)
        {
            return result.Article is { } article
                ? Ok(article)
                : NoContent();
        }

        if (result.Code == "invalid" &&
            result.Errors is not null)
        {
            return ValidationProblem(
                new ValidationProblemDetails(
                    result.Errors.ToDictionary(
                        e => e.Key,
                        e => e.Value)));
        }

        var error = new
        {
            code = result.Code
        };

        return result.Code switch
        {
            "denied" =>
                Forbid(),

            "not_found" =>
                NotFound(error),

            "invalid" =>
                BadRequest(error),

            "draft_changed" or
            "no_draft" or
            "not_published" or
            "media_not_ready" or
            "conflict" =>
                Conflict(error),

            _ => Problem(
                statusCode:
                    StatusCodes.Status500InternalServerError,
                title:
                    "An unexpected blog publication error occurred.")
        };
    }
}
