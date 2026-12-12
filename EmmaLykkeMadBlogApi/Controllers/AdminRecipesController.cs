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
    [HttpGet("references/search")]
    [ResponseCache(
        NoStore = true,
        Location = ResponseCacheLocation.None)]
    public async Task<ActionResult<
        IReadOnlyList<AdminRecipeReferenceOption>>>
        SearchReferences(
            [FromQuery] string? search,
            [FromQuery] string? excludeSlug,
            [FromQuery] int[]? selectedId,
            CancellationToken ct)
    {
        if (!Guid.TryParse(
                User.FindFirstValue(
                    ClaimTypes.NameIdentifier),
                out _))
        {
            return Unauthorized();
        }

        selectedId ??= Array.Empty<int>();

        if ((search?.Length ?? 0) > 200 ||
            (excludeSlug?.Length ?? 0) > 200 ||
            selectedId.Length >
                RecipeReferenceRules.MaxReferences ||
            selectedId.Any(id => id <= 0))
        {
            return BadRequest();
        }

        var ids = selectedId
            .Distinct()
            .ToArray();

        Response.Headers["Cache-Control"] =
            "private, no-store, max-age=0";

        Response.Headers["X-Content-Type-Options"] =
            "nosniff";

        return Ok(
            await recipes.SearchReferenceRecipesAsync(
                search,
                excludeSlug,
                ids,
                ct));
    }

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

    
    [HttpPut("{slug}/images")]
    [RequestSizeLimit(JsonBodyLimit)]
    public async Task<ActionResult<RecipeGalleryResponse>> UpdateGallery(
        string slug, RecipeGalleryUpdateRequest request, CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var adminId))
            return Unauthorized();

        return GalleryResult(await images.UpdateAsync(adminId, slug, request, ct));
    }

    [HttpPost("{slug}/images/cropped")]
    [RequestSizeLimit(RecipeImageSpec.MaxUploadBytes)]
    public async Task<ActionResult<RecipeGalleryResponse>>
        AppendCroppedImage(
            string slug,
            [FromQuery] string? alt,
            [FromQuery] string? version,
            [FromQuery] double? centerX,
            [FromQuery] double? centerY,
            [FromQuery] double? zoom,
            CancellationToken ct)
    {
        if (!Guid.TryParse(
            User.FindFirstValue(ClaimTypes.NameIdentifier),
            out var adminId))
        {
            return Unauthorized();
        }

        if (centerX is not { } x ||
            centerY is not { } y ||
            zoom is not { } z)
        {
            return BadRequest(new
            {
                code = "invalid_crop"
            });
        }

        var crop = new ImageCrop(x, y, z);

        if (!crop.IsValid())
            return BadRequest(new
            {
                code = "invalid_crop"
            });

        return GalleryResult(
            await images.AppendCroppedAsync(
                adminId,
                slug,
                alt,
                version,
                Request.Body,
                crop,
                ct));
    }

    [HttpGet("{slug}/images/{imageId:int}/source")]
    [ResponseCache(
        NoStore = true,
        Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> GetImageSource(
        string slug,
        int imageId,
        CancellationToken ct)
    {
        if (!Guid.TryParse(
            User.FindFirstValue(ClaimTypes.NameIdentifier),
            out _))
        {
            return Unauthorized();
        }

        if (imageId <= 0)
            return NotFound();

        var result = await images.GetSourceAsync(
            slug, imageId, ct);

        if (result is not { } source)
            return NotFound();

        Response.Headers["Cache-Control"] =
            "private, no-store, max-age=0";

        Response.Headers["X-Content-Type-Options"] =
            "nosniff";

        var culture =
            System.Globalization.CultureInfo.InvariantCulture;

        Response.Headers["X-Crop-Center-X"] =
            source.Crop.CenterX.ToString("R", culture);

        Response.Headers["X-Crop-Center-Y"] =
            source.Crop.CenterY.ToString("R", culture);

        Response.Headers["X-Crop-Zoom"] =
            source.Crop.Zoom.ToString("R", culture);

        return File(source.Image, "image/webp");
    }

    [HttpPut("{slug}/images/{imageId:int}/crop")]
    [RequestSizeLimit(JsonBodyLimit)]
    public async Task<ActionResult<RecipeGalleryResponse>>
        RecropImage(
            string slug,
            int imageId,
            RecipeImageCropRequest request,
            CancellationToken ct)
    {
        if (!Guid.TryParse(
            User.FindFirstValue(ClaimTypes.NameIdentifier),
            out var adminId))
        {
            return Unauthorized();
        }

        if (imageId <= 0)
            return NotFound();

        if (request.Crop is not { } crop ||
            !crop.IsValid())
        {
            return BadRequest(new
            {
                code = "invalid_crop"
            });
        }

        return GalleryResult(
            await images.RecropAsync(
                adminId,
                slug,
                imageId,
                request.Version,
                crop,
                ct));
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
