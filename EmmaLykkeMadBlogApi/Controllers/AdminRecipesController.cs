using System.Security.Claims;
using EmmaLykkeMadBlog.Infrastructure;
using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace EmmaLykkeMadBlog.Controllers;

// Admin only. The policy sits on the whole class (default deny), so no endpoint can be forgotten.
// The body is capped at 64 KB and requests are rate limited per user.
[ApiController]
[Authorize(Policy = AppPolicies.AdminOnly)]
[EnableRateLimiting("admin")]
[RequestSizeLimit(65_536)]
[Route("api/admin/recipes")]
public class AdminRecipesController(IAdminRecipeService recipes) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<AdminRecipeSaveResponse>> Create(
        AdminRecipeSaveRequest request, CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var adminId))
            return Unauthorized();

        var result = await recipes.CreateAsync(adminId, request, ct);

        return result.Succeeded
            ? Created($"/api/recipes/{result.Recipe!.Slug}", result.Recipe)
            : ValidationProblem(new ValidationProblemDetails(
                result.Errors.ToDictionary(e => e.Key, e => e.Value)));
    }

    
    // Every category, including empty ones, for the form's dropdown. Same protection as the rest of the class.
    [HttpGet("~/api/admin/categories")]
    public async Task<ActionResult<IReadOnlyList<AdminCategoryResponse>>> Categories(CancellationToken ct) =>
        Ok(await recipes.GetCategoriesAsync(ct));
    
    
    // Drafts are included: this is the admin's view of a recipe, found by its slug.
    [HttpGet("{slug}")]
    public async Task<ActionResult<AdminRecipeEditResponse>> Get(string slug, CancellationToken ct)
    {
        var recipe = await recipes.GetAsync(slug, ct);
        return recipe is null ? NotFound() : Ok(recipe);
    }

    [HttpPut("{slug}")]
    public async Task<ActionResult<AdminRecipeSaveResponse>> Update(
        string slug, AdminRecipeSaveRequest request, CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var adminId))
            return Unauthorized();

        var result = await recipes.UpdateAsync(adminId, slug, request, ct);

        if (result is null) return NotFound();

        return result.Succeeded
            ? Ok(result.Recipe)
            : ValidationProblem(new ValidationProblemDetails(
                result.Errors.ToDictionary(e => e.Key, e => e.Value)));
    }

    [HttpDelete("{slug}")]
    public async Task<IActionResult> Delete(string slug, CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var adminId))
            return Unauthorized();

        return await recipes.DeleteAsync(adminId, slug, ct) ? NoContent() : NotFound();
    }
}