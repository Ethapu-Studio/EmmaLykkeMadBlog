using System.Security.Claims;
using EmmaLykkeMadBlog.DTOs;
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
[Route("api/admin/taxonomy")]
[ResponseCache(
    NoStore = true,
    Location = ResponseCacheLocation.None)]
public sealed class AdminTaxonomyController(
    IAdminTaxonomyService taxonomy) : ControllerBase
{
    private const int JsonBodyLimit = 65_536;

    [HttpGet]
    public async Task<ActionResult<AdminTaxonomyResponse>> Get(
        CancellationToken ct)
    {
        if (!TryGetAdminId(out _))
            return Unauthorized();

        return Ok(await taxonomy.GetAsync(ct));
    }

    // ---------- Categories ----------

    [HttpPost("categories")]
    [RequestSizeLimit(JsonBodyLimit)]
    public async Task<IActionResult> CreateCategory(
        AdminTaxonomyNameRequest request,
        CancellationToken ct)
    {
        if (!TryGetAdminId(out var adminId))
            return Unauthorized();

        return ToResponse(
            await taxonomy.CreateCategoryAsync(
                adminId, request.Name, ct));
    }

    [HttpPut("categories/{id:int}")]
    [RequestSizeLimit(JsonBodyLimit)]
    public async Task<IActionResult> RenameCategory(
        int id,
        AdminTaxonomyNameRequest request,
        CancellationToken ct)
    {
        if (!TryGetAdminId(out var adminId))
            return Unauthorized();

        if (id <= 0)
            return NotFound();

        return ToResponse(
            await taxonomy.RenameCategoryAsync(
                adminId, id, request.Name, ct));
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

        return ToResponse(
            await taxonomy.DeleteCategoryAsync(
                adminId, id, ct));
    }

    [HttpPut("categories/order")]
    [RequestSizeLimit(JsonBodyLimit)]
    public async Task<IActionResult> ReorderCategories(
        AdminCategoryOrderRequest request,
        CancellationToken ct)
    {
        if (!TryGetAdminId(out var adminId))
            return Unauthorized();

        return ToResponse(
            await taxonomy.ReorderCategoriesAsync(
                adminId, request, ct));
    }

    // ---------- Tags ----------

    [HttpPost("tags")]
    [RequestSizeLimit(JsonBodyLimit)]
    public async Task<IActionResult> CreateTag(
        AdminTaxonomyNameRequest request,
        CancellationToken ct)
    {
        if (!TryGetAdminId(out var adminId))
            return Unauthorized();

        return ToResponse(
            await taxonomy.CreateTagAsync(
                adminId, request.Name, ct));
    }

    [HttpPut("tags/{id:int}")]
    [RequestSizeLimit(JsonBodyLimit)]
    public async Task<IActionResult> RenameTag(
        int id,
        AdminTaxonomyNameRequest request,
        CancellationToken ct)
    {
        if (!TryGetAdminId(out var adminId))
            return Unauthorized();

        if (id <= 0)
            return NotFound();

        return ToResponse(
            await taxonomy.RenameTagAsync(
                adminId, id, request.Name, ct));
    }

    [HttpDelete("tags/{id:int}")]
    public async Task<IActionResult> DeleteTag(
        int id,
        [FromQuery] bool confirmRemoveAssociations,
        CancellationToken ct)
    {
        if (!TryGetAdminId(out var adminId))
            return Unauthorized();

        if (id <= 0)
            return NotFound();

        return ToResponse(
            await taxonomy.DeleteTagAsync(
                adminId, id, confirmRemoveAssociations, ct));
    }

    // ---------- Helpers ----------

    private bool TryGetAdminId(out Guid adminId) =>
        Guid.TryParse(
            User.FindFirstValue(ClaimTypes.NameIdentifier),
            out adminId);

    private IActionResult ToResponse(
        AdminTaxonomyResult result)
    {
        var error = new { code = result.Code };

        return result.Code switch
        {
            "ok" => NoContent(),

            "not_found" => NotFound(error),

            "invalid_name" or
            "invalid_order" => BadRequest(error),

            "duplicate_name" or
            "category_in_use" or
            "tag_in_use" or
            "order_changed" or
            "conflict" => Conflict(error),

            _ => Problem(
                statusCode: StatusCodes.Status500InternalServerError,
                title: "An unexpected taxonomy error occurred.")
        };
    }
}
