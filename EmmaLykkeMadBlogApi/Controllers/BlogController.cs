using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EmmaLykkeMadBlog.Controllers;

// Public and read-only. Draft content is never returned.
[ApiController]
[AllowAnonymous]
[Route("api/blog")]
[ResponseCache(
    NoStore = true,
    Location = ResponseCacheLocation.None)]
public sealed class BlogController(
    IBlogService blog) : ControllerBase
{
    private const int MaxSearchLength = 200;
    private const int MaxPage = 10000;
    private const int MaxPageSize = 24;

    [HttpGet]
    public async Task<ActionResult<BlogArticleListResponse>>
        List(
            CancellationToken ct,
            [FromQuery] string? category = null,
            [FromQuery] string? search = null,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 12)
    {
        if (!ValidFilter(
                category,
                BlogRules.MaxCategoryNameLength) ||
            !ValidFilter(search, MaxSearchLength) ||
            page < 1 ||
            page > MaxPage ||
            pageSize < 1 ||
            pageSize > MaxPageSize)
        {
            return BadRequest(new
            {
                code = "invalid_filter"
            });
        }

        return Ok(
            await blog.GetArticlesAsync(
                category,
                search,
                page,
                pageSize,
                ct));
    }

    [HttpGet("categories")]
    public async Task<
        ActionResult<IReadOnlyList<BlogCategoryResponse>>>
        Categories(CancellationToken ct) =>
        Ok(await blog.GetCategoriesAsync(ct));

    [HttpGet("articles/{slug}")]
    public async Task<ActionResult<BlogArticleDetailResponse>>
        Detail(
            string slug,
            CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(slug) ||
            slug.Length > BlogRules.MaxTitleLength ||
            slug.Any(char.IsControl))
        {
            return NotFound();
        }

        var article =
            await blog.GetDetailAsync(slug, ct);

        return article is null
            ? NotFound()
            : Ok(article);
    }

    private static bool ValidFilter(
        string? value,
        int maximum) =>
        value is null ||
        (value.Length <= maximum &&
         !value.Any(char.IsControl));
}
