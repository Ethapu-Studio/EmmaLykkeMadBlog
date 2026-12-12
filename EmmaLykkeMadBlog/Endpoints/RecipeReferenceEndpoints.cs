using System.Globalization;
using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;
using Microsoft.AspNetCore.Authentication;

namespace EmmaLykkeMadBlog.Endpoints;

public static class RecipeReferenceEndpoints
{
    public static void MapRecipeReferenceEndpoints(
        this WebApplication app)
    {
        app.MapGet(
                "/admin/recipe-references/search",
                SearchAsync)
            .RequireAuthorization(
                policy => policy.RequireRole("Admin"));
    }

    private static async Task<IResult> SearchAsync(
        HttpContext http,
        IAdminRecipeApiClient api,
        CancellationToken ct)
    {
        var response = http.Response;

        response.Headers["Cache-Control"] =
            "private, no-store, max-age=0";

        response.Headers["Pragma"] =
            "no-cache";

        response.Headers["X-Content-Type-Options"] =
            "nosniff";

        response.Headers["Cross-Origin-Resource-Policy"] =
            "same-origin";

        response.Headers["X-Robots-Tag"] =
            "noindex, nofollow";

        // Reject cross-origin browser requests.
        // Missing Fetch Metadata headers are permitted for
        // older browsers. Authorization remains mandatory.
        var fetchSite = http.Request.Headers[
            "Sec-Fetch-Site"].ToString();

        if (string.Equals(
                fetchSite,
                "cross-site",
                StringComparison.OrdinalIgnoreCase) ||
            string.Equals(
                fetchSite,
                "same-site",
                StringComparison.OrdinalIgnoreCase))
        {
            return Results.StatusCode(
                StatusCodes.Status403Forbidden);
        }

        // Access tokens remain on the frontend server.
        var token = await http.GetTokenAsync(
            "access_token");

        if (string.IsNullOrWhiteSpace(token))
        {
            return Results.StatusCode(
                StatusCodes.Status401Unauthorized);
        }

        // Bound and validate all query parameters before
        // forwarding them to the backend API.
        if (http.Request.QueryString.Value is
            { Length: > 4096 })
        {
            return Results.BadRequest();
        }

        var query = http.Request.Query;

        foreach (var key in query.Keys)
        {
            if (!string.Equals(
                    key,
                    "search",
                    StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(
                    key,
                    "excludeSlug",
                    StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(
                    key,
                    "selectedId",
                    StringComparison.OrdinalIgnoreCase))
            {
                return Results.BadRequest();
            }
        }

        var searchValues = query["search"];
        var excludeValues = query["excludeSlug"];

        if (searchValues.Count > 1 ||
            excludeValues.Count > 1)
        {
            return Results.BadRequest();
        }

        var search = searchValues.ToString().Trim();

        var excludeSlug =
            excludeValues.ToString().Trim();

        if (search.Length > 200 ||
            excludeSlug.Length > 200 ||
            search.Any(char.IsControl) ||
            excludeSlug.Any(char.IsControl))
        {
            return Results.BadRequest();
        }

        if (excludeSlug.Length > 0 &&
            excludeSlug.Any(c =>
                !(c is >= 'a' and <= 'z' ||
                  c is >= '0' and <= '9' ||
                  c == '-')))
        {
            return Results.BadRequest();
        }

        var rawIds = query["selectedId"];

        if (rawIds.Count >
            RecipeReferenceRules.MaxReferences)
        {
            return Results.BadRequest();
        }

        var selectedIds = new HashSet<int>();

        foreach (var value in rawIds)
        {
            if (!int.TryParse(
                    value,
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out var id) ||
                id <= 0 ||
                !selectedIds.Add(id))
            {
                return Results.BadRequest();
            }
        }

        var result =
            await api.SearchReferenceRecipesAsync(
                token,
                search.Length == 0 ? null : search,
                excludeSlug.Length == 0
                    ? null
                    : excludeSlug,
                selectedIds,
                ct);

        if (result.Status == ApiStatus.Ok &&
            result.Value is not null)
        {
            // Return recipe selection information only.
            // Never forward tokens, headers or raw API errors.
            return Results.Ok(result.Value);
        }

        return result.Status switch
        {
            ApiStatus.Denied =>
                Results.StatusCode(
                    StatusCodes.Status403Forbidden),

            ApiStatus.Invalid =>
                Results.BadRequest(),

            ApiStatus.NotFound =>
                Results.NotFound(),

            _ =>
                Results.StatusCode(
                    StatusCodes.Status503ServiceUnavailable)
        };
    }
}
