using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Services;
using EmmaLykkeMadBlog.Utility.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;

namespace EmmaLykkeMadBlog.Endpoints;

public static class WebsitePaletteEndpoints
{
    public static void MapWebsitePaletteEndpoints(
        this WebApplication app)
    {
        app.MapPost("/admin/design", Save)
            .RequireAuthorization(
                policy => policy.RequireRole("Admin"))
            .RequireRateLimiting("auth")
            .WithMetadata(new RequestSizeLimitAttribute(8192));
    }

    private static async Task<IResult> Save(
        HttpContext http,
        IFormCollection form,
        WebsitePaletteClient client,
        CancellationToken ct)
    {
        http.Response.Headers.CacheControl = "no-store";

        var token = await http.GetTokenAsync("access_token");

        if (string.IsNullOrWhiteSpace(token))
            return Results.Unauthorized();

        string Read(string key) =>
            form[key].Count == 1
                ? form[key].ToString()
                : string.Empty;

        var palette = new WebsitePalette(
            Read("Primary"),
            Read("PrimaryHover"),
            Read("HeaderBackground"),
            Read("PageBackground"),
            Read("Surface"),
            Read("Muted"),
            Read("Border"));

        if (!palette.IsValid())
        {
            return Results.BadRequest(new
            {
                message = "Kontrollér HEX-farver og kontrasten mellem tekst og baggrund."
            });
        }

        var status = await client.SaveAsync(
            token, palette, ct);

        return status switch
        {
            ApiStatus.Ok => Results.NoContent(),

            ApiStatus.Invalid => Results.BadRequest(new
            {
                message = "Farverne er ugyldige."
            }),

            ApiStatus.Denied => Results.Json(new
            {
                message = "Du har ikke adgang. Log ind igen."
            }, statusCode: 403),

            _ => Results.Json(new
            {
                message = "Farverne kunne ikke gemmes. Prøv igen."
            }, statusCode: 503)
        };
    }
}
