using System.Globalization;
using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;

namespace EmmaLykkeMadBlog.Endpoints;

public static class TaxonomyEndpoints
{
    private const int BodyLimit = 65_536;
    private const int MaxOrderItems = 1000;

    public static void MapTaxonomyEndpoints(
        this WebApplication app)
    {
        var group = app.MapGroup("/admin/taxonomy")
            .RequireAuthorization(
                policy => policy.RequireRole("Admin"));

        group.MapGet("", Get);

        group.MapPost("/{operation}", Mutate)
            .WithMetadata(
                new RequestSizeLimitAttribute(BodyLimit));
    }

    private static async Task<IResult> Get(
        HttpContext http,
        IAdminTaxonomyApiClient api,
        CancellationToken ct)
    {
        ProtectResponse(http);

        if (IsCrossSite(http))
            return Error(403, "denied");

        var token =
            await http.GetTokenAsync("access_token");

        if (string.IsNullOrWhiteSpace(token))
            return Error(401, "unauthorized");

        var result = await api.GetAsync(token, ct);

        return ToResponse(result);
    }

    private static async Task<IResult> Mutate(
        string operation,
        HttpContext http,
        IAntiforgery antiforgery,
        IAdminTaxonomyApiClient api,
        CancellationToken ct)
    {
        ProtectResponse(http);

        if (IsCrossSite(http))
            return Error(403, "denied");

        if (!http.Request.HasFormContentType)
            return Error(415, "invalid");

        if (http.Request.ContentLength > BodyLimit)
            return Error(413, "invalid");

        var token =
            await http.GetTokenAsync("access_token");

        if (string.IsNullOrWhiteSpace(token))
            return Error(401, "unauthorized");

        try
        {
            // Explicit validation: the form is read manually,
            // so automatic antiforgery metadata is not assumed.
            await antiforgery.ValidateRequestAsync(http);
        }
        catch (AntiforgeryValidationException)
        {
            return Error(400, "invalid_antiforgery");
        }

        IFormCollection form;

        try
        {
            form = await http.Request.ReadFormAsync(ct);
        }
        catch (InvalidDataException)
        {
            return Error(400, "invalid");
        }
        catch (BadHttpRequestException ex)
        {
            return Error(
                ex.StatusCode == 413 ? 413 : 400,
                "invalid");
        }

        string? Read(string key) =>
            form[key].Count == 1
                ? form[key].ToString()
                : null;

        var name = Read("Name")?.Trim();

        var hasValidName =
            !string.IsNullOrWhiteSpace(name) &&
            name.Length <= 100;

        var hasValidId = int.TryParse(
            Read("Id"),
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out var id) && id > 0;

        TaxonomyApiResult result;

        // Explicit operation allowlist. No arbitrary API URLs
        // or HTTP methods are accepted from the browser.
        switch (operation)
        {
            case "create-category":
                if (!hasValidName)
                    return Error(400, "invalid_name");

                result = await api.CreateCategoryAsync(
                    token, name!, ct);
                break;

            case "rename-category":
                if (!hasValidId)
                    return Error(400, "invalid");

                if (!hasValidName)
                    return Error(400, "invalid_name");

                result = await api.RenameCategoryAsync(
                    token, id, name!, ct);
                break;

            case "delete-category":
                if (!hasValidId)
                    return Error(400, "invalid");

                result = await api.DeleteCategoryAsync(
                    token, id, ct);
                break;

            case "reorder-categories":
                var ids = ReadIds(form, "CategoryIds");
                var expected = ReadIds(
                    form, "ExpectedCategoryIds");

                if (ids is null ||
                    expected is null ||
                    ids.Length != expected.Length ||
                    !ids.ToHashSet().SetEquals(expected))
                {
                    return Error(400, "invalid_order");
                }

                result = await api.ReorderCategoriesAsync(
                    token,
                    new AdminCategoryOrderRequest(
                        ids, expected),
                    ct);
                break;

            case "create-tag":
                if (!hasValidName)
                    return Error(400, "invalid_name");

                result = await api.CreateTagAsync(
                    token, name!, ct);
                break;

            case "rename-tag":
                if (!hasValidId)
                    return Error(400, "invalid");

                if (!hasValidName)
                    return Error(400, "invalid_name");

                result = await api.RenameTagAsync(
                    token, id, name!, ct);
                break;

            case "delete-tag":
                if (!hasValidId)
                    return Error(400, "invalid");

                var confirmed = string.Equals(
                    Read("ConfirmRemoveAssociations"),
                    "true",
                    StringComparison.Ordinal);

                result = await api.DeleteTagAsync(
                    token, id, confirmed, ct);
                break;

            default:
                return Error(404, "not_found");
        }

        return ToResponse(result);
    }

    private static int[]? ReadIds(
        IFormCollection form,
        string key)
    {
        // Comma-separated integers keep the request compact.
        if (form[key].Count != 1)
            return null;

        var raw = form[key].ToString();

        if (raw.Length == 0)
            return [];

        var entries = raw.Split(',');

        if (entries.Length > MaxOrderItems)
            return null;

        var ids = new int[entries.Length];
        var seen = new HashSet<int>();

        for (var i = 0; i < entries.Length; i++)
        {
            if (!int.TryParse(
                    entries[i],
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out var id) ||
                id <= 0 ||
                !seen.Add(id))
            {
                return null;
            }

            ids[i] = id;
        }

        return ids;
    }

    private static bool IsCrossSite(HttpContext http) =>
        string.Equals(
            http.Request.Headers["Sec-Fetch-Site"]
                .ToString(),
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

    private static IResult ToResponse(
        TaxonomyApiResult result)
    {
        if (result.Status == 200 &&
            result.Value is not null)
        {
            return Results.Ok(result.Value);
        }

        if (result.Status == 204)
            return Results.NoContent();

        return Error(result.Status, result.Code);
    }

    private static IResult Error(int status, string code) =>
        Results.Json(new
        {
            code,
            message = MessageFor(code)
        }, statusCode: status);

    private static string MessageFor(string code) =>
        code switch
        {
            "invalid_name" =>
                "Indtast et gyldigt navn på højst 100 tegn.",

            "duplicate_name" =>
                "Navnet findes allerede.",

            "category_in_use" =>
                "Kategorien kan ikke slettes, fordi den bruges af opskrifter.",

            "tag_in_use" =>
                "Bekræft, at tagget må fjernes fra opskrifterne.",

            "invalid_order" =>
                "Rækkefølgen er ugyldig.",

            "order_changed" =>
                "Kategorierne er blevet ændret. Opdatér listen og prøv igen.",

            "not_found" =>
                "Kategorien eller tagget findes ikke længere.",

            "conflict" =>
                "Der er sket en samtidig ændring. Opdatér listen og prøv igen.",

            "unauthorized" or "denied" =>
                "Du har ikke adgang. Log ind igen.",

            "invalid_antiforgery" =>
                "Sessionen er udløbet. Genindlæs siden og prøv igen.",

            "rate_limited" =>
                "For mange forespørgsler. Prøv igen om lidt.",

            "invalid" =>
                "Forespørgslen er ugyldig.",

            _ =>
                "Ændringen kunne ikke bekræftes. Opdatér listen og prøv igen."
        };
}
