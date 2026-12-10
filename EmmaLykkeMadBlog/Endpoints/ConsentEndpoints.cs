using EmmaLykkeMadBlog.Services;

namespace EmmaLykkeMadBlog.Endpoints;

public static class ConsentEndpoints
{
    public static void MapConsentEndpoints(
        this WebApplication app)
    {
        app.MapPost("/cookies/samtykke", Save);
    }

    private static IResult Save(
        HttpContext http,
        IFormCollection form,
        CookieConsentService consent)
    {
        http.Response.Headers["Cache-Control"] =
            "no-store";

        if (form["choice"].Count != 1)
        {
            return Results.BadRequest();
        }

        var choice = form["choice"].ToString() switch
        {
            "all" => CookieConsentChoice.Statistics,

            "statistics" =>
                CookieConsentChoice.Statistics,

            "necessary" =>
                CookieConsentChoice.NecessaryOnly,

            _ => (CookieConsentChoice?)null
        };

        if (choice is null)
        {
            return Results.BadRequest();
        }

        consent.Save(http.Response, choice.Value);

        return Results.LocalRedirect(
            SafeReturnPath(form["returnUrl"].ToString()));
    }

    private static string SafeReturnPath(string? value)
    {
        if (string.IsNullOrEmpty(value) ||
            value.Length > 512 ||
            value[0] != '/' ||
            value.Contains('\\') ||
            value.Contains('?') ||
            value.Contains('#') ||
            value.Any(char.IsControl) ||
            (value.Length > 1 && value[1] == '/'))
        {
            return "/";
        }

        // Do not redirect consent submissions into
        // authentication or other POST endpoints.
        if (value.StartsWith(
                "/auth/", StringComparison.OrdinalIgnoreCase) ||
            value.StartsWith(
                "/cookies/", StringComparison.OrdinalIgnoreCase))
        {
            return "/";
        }

        return value;
    }
}
