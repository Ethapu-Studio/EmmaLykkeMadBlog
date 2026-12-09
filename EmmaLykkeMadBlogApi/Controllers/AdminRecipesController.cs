using System.Security.Claims;
using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Infrastructure;
using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace EmmaLykkeMadBlog.Controllers;

// Admin only. The policy sits on the whole class (default deny), so no endpoint can be forgotten.
// Request bodies are capped per action (64 KB of JSON, 50 MB for an image) and requests are rate limited per user.
[ApiController]
[Authorize(Policy = AppPolicies.AdminOnly)]
[EnableRateLimiting("admin")]
[Route("api/admin/recipes")]
public class AdminRecipesController(IAdminRecipeService recipes, IRecipeImageService images) : ControllerBase
{
    private const int JsonBodyLimit = 65_536;
    [HttpPost]
    [RequestSizeLimit(JsonBodyLimit)]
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
    [RequestSizeLimit(JsonBodyLimit)]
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

    
    [HttpPost("{slug}/images")]
    [RequestSizeLimit(RecipeImageSpec.MaxUploadBytes)]
    public async Task<ActionResult<RecipeGalleryResponse>> AppendImage(
        string slug, [FromQuery] string? alt,
        [FromQuery] string? version, CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var adminId))
            return Unauthorized();

        return GalleryResult(await images.AppendAsync(
            adminId, slug, alt, version, Request.Body, ct));
    }

    [HttpPut("{slug}/images")]
    [RequestSizeLimit(JsonBodyLimit)]
    public async Task<ActionResult<RecipeGalleryResponse>> UpdateGallery(
        string slug, RecipeGalleryUpdateRequest request, CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var adminId))
            return Unauthorized();

        return GalleryResult(await images.UpdateAsync(adminId, slug, request, ct));
    }

    private ActionResult<RecipeGalleryResponse> GalleryResult(RecipeGalleryResult result)
    {
        if (result.Gallery is not null) return Ok(result.Gallery);
        if (result.ErrorCode == "not_found") return NotFound();
        if (result.ErrorCode == "gallery_changed") return Conflict();

        return ValidationProblem(new ValidationProblemDetails(
            new Dictionary<string, string[]> { ["Image"] = [result.ErrorCode!] }));
    }
}