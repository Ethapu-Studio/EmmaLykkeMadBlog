using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;

namespace EmmaLykkeMadBlog.Endpoints;

public static class PortraitEndpoints
{
    public static void MapPortraitEndpoints(
        this WebApplication app)
    {
        app.MapPost("/admin/profilbillede", Upload)
            .RequireAuthorization(
                policy => policy.RequireRole("Admin"))
            .RequireRateLimiting("auth")
            .WithMetadata(new RequestSizeLimitAttribute(
                OwnerPortraitSpec.MaxUploadBytes + 65536));
    }

    private static async Task<IResult> Upload(
        [FromForm] IFormFile? image,
        HttpContext http,
        IAdminPortraitApiClient api,
        CancellationToken ct)
    {
        var token = await http.GetTokenAsync("access_token");

        if (string.IsNullOrWhiteSpace(token))
            return Results.LocalRedirect("/?auth=required");

        if (image is null ||
            image.Length == 0 ||
            image.Length > OwnerPortraitSpec.MaxUploadBytes)
            return Results.LocalRedirect(
                "/?profilbillede=ugyldigt");

        await using var stream = image.OpenReadStream();

        var status = await api.UploadAsync(
            token, stream, ct);

        return Results.LocalRedirect(status switch
        {
            ApiStatus.Ok => "/?profilbillede=gemt",
            ApiStatus.Invalid => "/?profilbillede=ugyldigt",
            ApiStatus.Denied => "/?profilbillede=afvist",
            _ => "/?profilbillede=fejl"
        });
    }
}