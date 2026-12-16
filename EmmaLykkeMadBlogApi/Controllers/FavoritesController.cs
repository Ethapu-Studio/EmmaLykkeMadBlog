using System.Security.Claims;
using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace EmmaLykkeMadBlog.Controllers;

// Signed-in users only. Every answer is private to the caller, so nothing here may be cached.
// The user id always comes from the token, never from the address or a body.
[ApiController]
[Authorize]
[EnableRateLimiting("favorites")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/favorites")]
public class FavoritesController(IFavoriteService favorites, IRecipeService recipes) : ControllerBase
{
    // Far above any real slug. It only stops absurd input early.
    private const int MaxSlugLength = 300;

    // Used by the frontend server to fill the hearts. Only published recipes are listed.
    [HttpGet("slugs")]
    public async Task<ActionResult<FavoriteSlugsResponse>> Slugs(CancellationToken ct)
    {
        if (!TryGetUserId(out var userId)) return Unauthorized();

        return Ok(await favorites.GetSlugsAsync(userId, ct));
    }

    // Safe to repeat: a recipe that is already a favorite stays a favorite.
    // Missing and unpublished recipes give the same 404.
    [HttpPut("{slug}")]
    public async Task<IActionResult> Add(string slug, CancellationToken ct)
    {
        if (!TryGetUserId(out var userId)) return Unauthorized();
        if (slug.Length > MaxSlugLength) return NotFound();

        return await favorites.AddAsync(userId, slug, ct) ? NoContent() : NotFound();
    }

    // Safe to repeat: removing something that is not a favorite is not an error.
    [HttpDelete("{slug}")]
    public async Task<IActionResult> Remove(string slug, CancellationToken ct)
    {
        if (!TryGetUserId(out var userId)) return Unauthorized();
        if (slug.Length > MaxSlugLength) return NoContent();

        await favorites.RemoveAsync(userId, slug, ct);
        return NoContent();
    }

    // The caller's own favorites, searched, filtered, sorted and paged like the public recipe list.
    // The request model validates its input, so a bad query string gets a 400 before the service runs.
    [HttpGet("recipes")]
    public async Task<ActionResult<RecipeListResponse>> Recipes([FromQuery] RecipeListRequest request, CancellationToken ct)
    {
        if (!TryGetUserId(out var userId)) return Unauthorized();

        return Ok(await recipes.GetFavoritesListAsync(userId, request, ct));
    }

    private bool TryGetUserId(out Guid userId) =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out userId);
}
