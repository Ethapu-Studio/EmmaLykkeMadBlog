using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EmmaLykkeMadBlog.Controllers;

// Called by the frontend server when a blog article renders. Input is validated by the request model.
[ApiController]
[AllowAnonymous]
[Route("api/blog/articles")]
[ResponseCache(
    NoStore = true,
    Location = ResponseCacheLocation.None)]
public sealed class BlogViewController(IBlogViewService views) : ControllerBase
{
    private const int SmallJsonLimit = 1024;

    // Unknown and unpublished articles give the same 404.
    [HttpPost("{slug}/view")]
    [RequestSizeLimit(SmallJsonLimit)]
    public async Task<IActionResult> View(
        string slug,
        [FromBody] BlogViewRequest request,
        CancellationToken ct) =>
        await views.RegisterViewAsync(slug, request.VisitorId, ct)
            ? NoContent()
            : NotFound();
}
