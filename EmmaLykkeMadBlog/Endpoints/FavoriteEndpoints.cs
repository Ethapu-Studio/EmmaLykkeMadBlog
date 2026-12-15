using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Services.Interfaces;
using Microsoft.AspNetCore.Authentication;

namespace EmmaLykkeMadBlog.Endpoints;

// What the hearts post to. Signed-in visitors only. The POST is antiforgery-protected (UseAntiforgery) and is
// answered with a redirect (a plain form post) or with a status code (when the page's script asks for JSON).
// The wanted state is always explicit ("on" or "off"), so a repeated or double click can never flip it by mistake.
public static class FavoriteEndpoints
{
    private const int MaxSlugLength = 300;

    private static readonly string[] BlockedReturnPrefixes = ["/auth/", "/cookies/", "/favoriter"];

    public static void MapFavoriteEndpoints(this WebApplication app)
    {
        app.MapPost("/favoriter/{slug}", Set);
    }

    // The unused form parameter makes the antiforgery check apply to this POST too.
    private static async Task<IResult> Set(
        string slug, IFormCollection form, HttpContext http, IFavoriteApiClient api, CancellationToken ct)
    {
        http.Response.Headers["Cache-Control"] = "private, no-store, max-age=0";

        var wantsJson = http.Request.Headers.Accept.ToString()
            .Contains("application/json", StringComparison.OrdinalIgnoreCase);
        var returnUrl = SafeReturnPath(form["returnUrl"].ToString());

        var token = http.User.Identity?.IsAuthenticated == true
            ? await http.GetTokenAsync("access_token")
            : null;

        if (string.IsNullOrWhiteSpace(token))
        {
            return wantsJson
                ? Results.StatusCode(StatusCodes.Status401Unauthorized)
                : Back(returnUrl, "required");
        }

        var state = form["state"].Count == 1 ? form["state"].ToString() : "";
        if ((state != "on" && state != "off") || string.IsNullOrWhiteSpace(slug) || slug.Length > MaxSlugLength)
        {
            return wantsJson ? Results.BadRequest() : Results.LocalRedirect(returnUrl);
        }

        var status = state == "on"
            ? await api.AddAsync(token, slug, ct)
            : await api.RemoveAsync(token, slug, ct);

        if (wantsJson)
        {
            return status switch
            {
                ApiStatus.Ok => Results.NoContent(),
                ApiStatus.NotFound => Results.NotFound(),
                ApiStatus.Denied => Results.StatusCode(StatusCodes.Status401Unauthorized),
                _ => Results.StatusCode(StatusCodes.Status503ServiceUnavailable)
            };
        }

        return status == ApiStatus.Denied ? Back(returnUrl, "required") : Results.LocalRedirect(returnUrl);
    }

    // The login popup opens on ?auth=required (see auth-dialog.js).
    private static IResult Back(string returnUrl, string code) =>
        Results.LocalRedirect(returnUrl + (returnUrl.Contains('?') ? "&" : "?") + "auth=" + code);

    // Only plain local paths are accepted (a query string is allowed, so filters survive). Anything else becomes "/".
    private static string SafeReturnPath(string? value)
    {
        if (string.IsNullOrEmpty(value) ||
            value.Length > 500 ||
            value[0] != '/' ||
            value.Contains('\\') ||
            value.Contains('#') ||
            value.Any(char.IsControl) ||
            (value.Length > 1 && value[1] == '/'))
        {
            return "/";
        }

        foreach (var prefix in BlockedReturnPrefixes)
        {
            if (value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return "/";
        }

        return value;
    }
}
