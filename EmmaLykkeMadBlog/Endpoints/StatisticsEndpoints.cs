using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;

namespace EmmaLykkeMadBlog.Endpoints;

// The statistics popup reads its numbers from here. Administrator only. The access token stays on the server.
public static class StatisticsEndpoints
{
    private const string InvalidPeriodText = "Vælg 7, 30 eller 90 dage.";
    private const string UnauthorizedText = "Du har ikke adgang. Log ind igen.";

    public static void MapStatisticsEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/admin/statistics-data")
            .RequireAuthorization(
                policy => policy.RequireRole("Admin"));

        group.MapGet("", Get);
    }

    private static async Task<IResult> Get(
        HttpContext http,
        IAdminStatisticsApiClient api,
        CancellationToken ct,
        [FromQuery] int days = 30)
    {
        ProtectResponse(http);

        if (IsCrossSite(http))
            return Error(403, "denied", "Du har ikke adgang.");

        if (!AdminStatisticsRules.AllowedDays.Contains(days))
            return Error(400, "invalid_period", InvalidPeriodText);

        var token = await http.GetTokenAsync("access_token");

        if (string.IsNullOrWhiteSpace(token))
            return Error(401, "unauthorized", UnauthorizedText);

        var result = await api.GetAsync(token, days, ct);

        return result.Status switch
        {
            ApiStatus.Ok when result.Value is not null =>
                Results.Ok(result.Value),

            ApiStatus.Invalid =>
                Error(400, "invalid_period", InvalidPeriodText),

            ApiStatus.Denied =>
                Error(401, "unauthorized", UnauthorizedText),

            _ =>
                Error(503, "unavailable", "Statistikken kan ikke hentes lige nu. Prøv igen om lidt.")
        };
    }

    private static bool IsCrossSite(HttpContext http) =>
        string.Equals(
            http.Request.Headers["Sec-Fetch-Site"].ToString(),
            "cross-site",
            StringComparison.OrdinalIgnoreCase);

    private static void ProtectResponse(HttpContext http)
    {
        http.Response.Headers.CacheControl =
            "private, no-store, max-age=0";

        http.Response.Headers.Pragma = "no-cache";

        http.Response.Headers["X-Content-Type-Options"] =
            "nosniff";

        http.Response.Headers["Cross-Origin-Resource-Policy"] =
            "same-origin";

        http.Response.Headers["X-Robots-Tag"] =
            "noindex, nofollow";
    }

    private static IResult Error(int status, string code, string message) =>
        Results.Json(new { code, message }, statusCode: status);
}
