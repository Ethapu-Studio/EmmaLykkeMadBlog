using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Services.Interfaces;
using Microsoft.AspNetCore.Authentication;

namespace EmmaLykkeMadBlog.Services;

// One instance per request: the API is asked at most once, however many hearts the page shows.
public sealed class FavoriteState(IHttpContextAccessor accessor, IFavoriteApiClient api) : IFavoriteState
{
    private static readonly IReadOnlySet<string> None = new HashSet<string>();

    private Task<IReadOnlySet<string>>? slugs;

    public bool IsSignedIn => accessor.HttpContext?.User.Identity?.IsAuthenticated == true;

    public Task<IReadOnlySet<string>> GetSlugsAsync() => slugs ??= LoadAsync();

    // Shared by every heart on the page, so it is not tied to one caller's cancellation.
    private async Task<IReadOnlySet<string>> LoadAsync()
    {
        var http = accessor.HttpContext;
        if (http is null || !IsSignedIn) return None;
        // The answer differs per visitor, so browsers and shared caches must not keep the page.
        if (!http.Response.HasStarted) http.Response.Headers["Cache-Control"] = "private, no-store, max-age=0";

        var token = await http.GetTokenAsync("access_token");
        if (string.IsNullOrWhiteSpace(token)) return None;

        var result = await api.GetSlugsAsync(token, CancellationToken.None);
        if (result.Status != ApiStatus.Ok || result.Value is null) return None;

        return new HashSet<string>(result.Value.Slugs, StringComparer.Ordinal);
    }
}
