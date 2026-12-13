using System.Security.Claims;
using EmmaLykkeMadBlog.Infrastructure;
using EmmaLykkeMadBlog.Repositories.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace EmmaLykkeMadBlog.Controllers;

[ApiController]
[Authorize(Policy = AppPolicies.AdminOnly)]
[EnableRateLimiting("admin")]
[Route("api/admin/blog/references")]
[ResponseCache(
    NoStore = true,
    Location = ResponseCacheLocation.None)]
public sealed class AdminBlogReferencesController(
    IBlogRepository blog,
    IAdminRecipeRepository recipes) : ControllerBase
{
    [HttpGet("search")]
    public async Task<IActionResult> Search(
        CancellationToken ct,
        [FromQuery] string? kind,
        [FromQuery] string? search,
        [FromQuery] int? excludeArticleId,
        [FromQuery] int[]? selectedId)
    {
        if (!Guid.TryParse(
                User.FindFirstValue(
                    ClaimTypes.NameIdentifier),
                out var adminId) ||
            adminId == Guid.Empty)
        {
            return Unauthorized();
        }

        selectedId ??= Array.Empty<int>();

        if (Request.QueryString.Value is
                { Length: > 8192 } ||
            !BlogReferenceSearchRules.IsValid(
                kind,
                search,
                excludeArticleId,
                selectedId))
        {
            return BadRequest(new
            {
                code = "invalid"
            });
        }

        var ids = selectedId
            .Distinct()
            .ToArray();

        search = string.IsNullOrWhiteSpace(search)
            ? null
            : search.Trim();

        Response.Headers["Cache-Control"] =
            "private, no-store, max-age=0";

        Response.Headers["Pragma"] =
            "no-cache";

        Response.Headers["X-Content-Type-Options"] =
            "nosniff";

        Response.Headers["X-Robots-Tag"] =
            "noindex, nofollow";

        if (kind == BlogReferenceSearchRules.Article)
        {
            return Ok(
                await blog.SearchArticleReferencesAsync(
                    search,
                    excludeArticleId,
                    ids,
                    ct));
        }

        // The existing repository supports arbitrary
        // selected ID collections. Its original recipe
        // administration endpoint still enforces the
        // separate five-reference limit.
        var options =
            await recipes.SearchReferenceRecipesAsync(
                search,
                excludeSlug: null,
                selectedIds: ids,
                ct: ct);

        var selectedKeys = ids.ToHashSet();

        var selected = options
            .Where(r => selectedKeys.Contains(r.Id))
            .Select(MapRecipe)
            .ToArray();

        var matches = options
            .Where(r => !selectedKeys.Contains(r.Id))
            .Take(BlogReferenceSearchRules.MaxResults)
            .Select(MapRecipe)
            .ToArray();

        return Ok(
            new AdminBlogReferenceSearchResponse(
                selected,
                matches));
    }

    private static AdminBlogReferenceItem MapRecipe(
        AdminRecipeReferenceOption recipe) =>
        new(
            recipe.Id,
            recipe.Slug,
            recipe.Title,
            recipe.TotalMinutes,

            // Do not advertise unpublished image paths
            // in the reference selection response.
            recipe.IsPublished
                ? recipe.ImagePath
                : null,

            recipe.IsPublished);
}
