using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;

namespace EmmaLykkeMadBlog.Endpoints;

public static class BlogEndpoints
{
    private const int SmallJsonLimit = 65_536;
    private const int MaxPage = 10000;
    private const int MaxPageSize = 100;

    public static void MapBlogEndpoints(
        this WebApplication app)
    {
        var group = app.MapGroup("/admin/blog-data")
            .RequireAuthorization(
                policy => policy.RequireRole("Admin"))
            .AddEndpointFilter(ProtectRequestAsync);

        // Combined recipe and blog draft retrieval.
        group.MapGet(
            "/drafts",
            ListDraftsAsync);

        group.MapPost(
                "/drafts/delete",
                DeleteUnifiedDraftAsync)
            .RequireRateLimiting("auth")
            .WithMetadata(
                new RequestSizeLimitAttribute(
                    SmallJsonLimit));

        group.MapPost(
                "/articles/save",
                SaveArticleAtomicallyAsync)
            .RequireRateLimiting("auth")
            .WithMetadata(
                new RequestSizeLimitAttribute(
                    BlogRules.JsonBodyLimit));

        // ---------- Article administration ----------

        group.MapGet(
            "/articles",
            ListArticlesAsync);

        group.MapPost(
                "/articles",
                CreateArticleAsync)
            .RequireRateLimiting("auth")
            .WithMetadata(
                new RequestSizeLimitAttribute(
                    SmallJsonLimit));

        group.MapGet(
            "/articles/{id:int}",
            GetDraftAsync);

        group.MapPut(
                "/articles/{id:int}/draft",
                SaveDraftAsync)
            .RequireRateLimiting("auth")
            .WithMetadata(
                new RequestSizeLimitAttribute(
                    BlogRules.JsonBodyLimit));

        // ---------- Publication lifecycle ----------

        group.MapPost(
                "/articles/{id:int}/publish",
                PublishAsync)
            .RequireRateLimiting("auth")
            .WithMetadata(
                new RequestSizeLimitAttribute(
                    SmallJsonLimit));

        group.MapPost(
                "/articles/{id:int}/unpublish",
                UnpublishAsync)
            .RequireRateLimiting("auth")
            .WithMetadata(
                new RequestSizeLimitAttribute(
                    SmallJsonLimit));

        group.MapPost(
                "/articles/{id:int}/discard-draft",
                DiscardDraftAsync)
            .RequireRateLimiting("auth")
            .WithMetadata(
                new RequestSizeLimitAttribute(
                    SmallJsonLimit));

        group.MapPost(
                "/articles/{id:int}/delete",
                DeleteArticleAsync)
            .RequireRateLimiting("auth")
            .WithMetadata(
                new RequestSizeLimitAttribute(
                    SmallJsonLimit));

        group.MapPut(
                "/articles/{id:int}/featured",
                SetFeaturedAsync)
            .RequireRateLimiting("auth")
            .WithMetadata(
                new RequestSizeLimitAttribute(
                    SmallJsonLimit));

        // ---------- Category administration ----------

        group.MapGet(
            "/categories",
            ListCategoriesAsync);

        group.MapPost(
                "/categories",
                CreateCategoryAsync)
            .RequireRateLimiting("auth")
            .WithMetadata(
                new RequestSizeLimitAttribute(
                    SmallJsonLimit));

        group.MapPut(
                "/categories/{id:int}",
                RenameCategoryAsync)
            .RequireRateLimiting("auth")
            .WithMetadata(
                new RequestSizeLimitAttribute(
                    SmallJsonLimit));

        group.MapDelete(
                "/categories/{id:int}",
                DeleteCategoryAsync)
            .RequireRateLimiting("auth")
            .WithMetadata(
                new RequestSizeLimitAttribute(
                    SmallJsonLimit));

        group.MapPut(
                "/categories/order",
                ReorderCategoriesAsync)
            .RequireRateLimiting("auth")
            .WithMetadata(
                new RequestSizeLimitAttribute(
                    SmallJsonLimit));
    }

    // ---------- Shared administration protection ----------

    private static async ValueTask<object?>
        ProtectRequestAsync(
            EndpointFilterInvocationContext context,
            EndpointFilterDelegate next)
    {
        var http = context.HttpContext;

        http.Response.Headers["Cache-Control"] =
            "private, no-store, max-age=0";

        http.Response.Headers["Pragma"] =
            "no-cache";

        http.Response.Headers["X-Content-Type-Options"] =
            "nosniff";

        http.Response.Headers["Cross-Origin-Resource-Policy"] =
            "same-origin";

        http.Response.Headers["X-Robots-Tag"] =
            "noindex, nofollow";

        // Reject cross-origin browser requests.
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
            return Error(
                StatusCodes.Status403Forbidden,
                "denied");
        }

        // Defense in depth: the endpoint group already
        // requires administrator authorization.
        if (http.User.Identity?.IsAuthenticated != true ||
            !http.User.IsInRole("Admin"))
        {
            return Error(
                StatusCodes.Status403Forbidden,
                "denied");
        }

        var token = await http.GetTokenAsync(
            "access_token");

        if (string.IsNullOrWhiteSpace(token))
        {
            return Error(
                StatusCodes.Status401Unauthorized,
                "auth_required");
        }

        // JSON endpoints require explicit antiforgery
        // validation. Form protection alone is insufficient.
        if (!HttpMethods.IsGet(http.Request.Method) &&
            !HttpMethods.IsHead(http.Request.Method))
        {
            var antiforgery =
                http.RequestServices
                    .GetRequiredService<IAntiforgery>();

            try
            {
                await antiforgery.ValidateRequestAsync(http);
            }
            catch (AntiforgeryValidationException)
            {
                return Error(
                    StatusCodes.Status400BadRequest,
                    "invalid_antiforgery");
            }
        }

        return await next(context);
    }

    // ---------- Article administration ----------

    private static async Task<IResult> ListArticlesAsync(
        HttpContext http,
        IAdminBlogApiClient api,
        CancellationToken ct,
        int page = 1,
        int pageSize = 25)
    {
        if (page < 1 ||
            page > MaxPage ||
            pageSize < 1 ||
            pageSize > MaxPageSize)
        {
            return Error(
                StatusCodes.Status400BadRequest,
                "invalid_paging");
        }

        var token = await GetAccessTokenAsync(http);

        return ToResult(
            await api.GetArticlesAsync(
                token, page, pageSize, ct));
    }

    private static async Task<IResult> CreateArticleAsync(
        AdminBlogCreateRequest request,
        HttpContext http,
        IAdminBlogApiClient api,
        CancellationToken ct)
    {
        var token = await GetAccessTokenAsync(http);

        return ToResult(
            await api.CreateArticleAsync(
                token, request, ct));
    }

    private static async Task<IResult> GetDraftAsync(
        int id,
        HttpContext http,
        IAdminBlogApiClient api,
        CancellationToken ct)
    {
        if (id <= 0)
            return Results.NotFound();

        var token = await GetAccessTokenAsync(http);

        return ToResult(
            await api.GetDraftAsync(
                token, id, ct));
    }

    private static async Task<IResult> SaveDraftAsync(
        int id,
        AdminBlogDraftRequest request,
        HttpContext http,
        IAdminBlogApiClient api,
        CancellationToken ct)
    {
        if (id <= 0)
            return Results.NotFound();

        var errors =
            BlogContentValidator.Validate(request);

        if (errors.Count != 0)
        {
            return ValidationError(errors);
        }

        if (!ValidVersion(request.Version))
        {
            return Error(
                StatusCodes.Status409Conflict,
                "draft_changed");
        }

        var token = await GetAccessTokenAsync(http);

        return ToResult(
            await api.SaveDraftAsync(
                token, id, request, ct));
    }

    // ---------- Publication lifecycle ----------

    private static async Task<IResult> PublishAsync(
        int id,
        AdminBlogPublishRequest request,
        HttpContext http,
        IAdminBlogApiClient api,
        CancellationToken ct)
    {
        if (id <= 0)
            return Results.NotFound();

        if (!ValidVersion(request.Version))
            return InvalidVersion();

        var token = await GetAccessTokenAsync(http);

        return ToResult(
            await api.PublishAsync(
                token, id, request.Version, ct));
    }

    private static async Task<IResult> UnpublishAsync(
        int id,
        AdminBlogPublishRequest request,
        HttpContext http,
        IAdminBlogApiClient api,
        CancellationToken ct)
    {
        if (id <= 0)
            return Results.NotFound();

        if (!ValidVersion(request.Version))
            return InvalidVersion();

        var token = await GetAccessTokenAsync(http);

        return ToResult(
            await api.UnpublishAsync(
                token, id, request.Version, ct));
    }

    private static async Task<IResult> DiscardDraftAsync(
        int id,
        AdminBlogPublishRequest request,
        HttpContext http,
        IAdminBlogApiClient api,
        CancellationToken ct)
    {
        if (id <= 0)
            return Results.NotFound();

        if (!ValidVersion(request.Version))
            return InvalidVersion();

        var token = await GetAccessTokenAsync(http);

        return ToResult(
            await api.DiscardDraftAsync(
                token, id, request.Version, ct),
            allowEmptySuccess: true);
    }

    private static async Task<IResult> DeleteArticleAsync(
        int id,
        AdminBlogPublishRequest request,
        HttpContext http,
        IAdminBlogApiClient api,
        CancellationToken ct)
    {
        if (id <= 0)
            return Results.NotFound();

        if (!ValidVersion(request.Version))
            return InvalidVersion();

        var token = await GetAccessTokenAsync(http);

        return ToResult(
            await api.DeleteArticleAsync(
                token, id, request.Version, ct),
            allowEmptySuccess: true);
    }

    private static async Task<IResult> SetFeaturedAsync(
        int id,
        AdminBlogFeatureRequest request,
        HttpContext http,
        IAdminBlogApiClient api,
        CancellationToken ct)
    {
        if (id <= 0)
            return Results.NotFound();

        var token = await GetAccessTokenAsync(http);

        return ToResult(
            await api.SetFeaturedAsync(
                token, id, request.IsFeatured, ct),
            allowEmptySuccess: true);
    }

    // ---------- Categories ----------

    private static async Task<IResult> ListCategoriesAsync(
        HttpContext http,
        IAdminBlogApiClient api,
        CancellationToken ct)
    {
        var token = await GetAccessTokenAsync(http);

        return ToResult(
            await api.GetCategoriesAsync(
                token, ct));
    }

    private static async Task<IResult> CreateCategoryAsync(
        AdminBlogCategoryRequest request,
        HttpContext http,
        IAdminBlogApiClient api,
        CancellationToken ct)
    {
        if (!ValidCategoryName(request.Name))
            return InvalidCategoryName();

        var token = await GetAccessTokenAsync(http);

        return ToResult(
            await api.CreateCategoryAsync(
                token, request.Name!, ct),
            allowEmptySuccess: true);
    }

    private static async Task<IResult> RenameCategoryAsync(
        int id,
        AdminBlogCategoryRequest request,
        HttpContext http,
        IAdminBlogApiClient api,
        CancellationToken ct)
    {
        if (id <= 0)
            return Results.NotFound();

        if (!ValidCategoryName(request.Name))
            return InvalidCategoryName();

        var token = await GetAccessTokenAsync(http);

        return ToResult(
            await api.RenameCategoryAsync(
                token, id, request.Name!, ct),
            allowEmptySuccess: true);
    }

    private static async Task<IResult> DeleteCategoryAsync(
        int id,
        HttpContext http,
        IAdminBlogApiClient api,
        CancellationToken ct)
    {
        if (id <= 0)
            return Results.NotFound();

        var token = await GetAccessTokenAsync(http);

        return ToResult(
            await api.DeleteCategoryAsync(
                token, id, ct),
            allowEmptySuccess: true);
    }

    private static async Task<IResult>
        ReorderCategoriesAsync(
            AdminCategoryOrderRequest request,
            HttpContext http,
            IAdminBlogApiClient api,
            CancellationToken ct)
    {
        var token = await GetAccessTokenAsync(http);

        return ToResult(
            await api.ReorderCategoriesAsync(
                token, request, ct),
            allowEmptySuccess: true);
    }

    // ---------- Unified draft manager ----------

    private static async Task<IResult> ListDraftsAsync(
        HttpContext http,
        IAdminDraftApiClient api,
        CancellationToken ct,
        string? kind = null,
        string? search = null,
        int page = 1,
        int pageSize = 20)
    {
        if (!AdminDraftRules.Valid(
            kind, search, page, pageSize))
        {
            return Error(
                StatusCodes.Status400BadRequest,
                "invalid");
        }

        var token = await GetAccessTokenAsync(http);

        return ToResult(
            await api.GetDraftsAsync(
                token,
                kind,
                search,
                page,
                pageSize,
                ct));
    }

    private static async Task<IResult>
        DeleteUnifiedDraftAsync(
            AdminDraftDeleteRequest request,
            HttpContext http,
            IAdminDraftApiClient api,
            CancellationToken ct)
    {
        if (!AdminDraftDeleteRules.Valid(request))
        {
            return Error(
                StatusCodes.Status400BadRequest,
                "invalid");
        }

        var token = await GetAccessTokenAsync(http);

        return ToResult(
            await api.DeleteDraftAsync(
                token, request, ct),
            allowEmptySuccess: true);
    }

    private static async Task<IResult>
        SaveArticleAtomicallyAsync(
            AdminBlogAtomicSaveRequest request,
            HttpContext http,
            IAdminBlogApiClient api,
            CancellationToken ct)
    {
        if (request is null ||
            request.Draft is null ||
            request.ArticleId is <= 0)
        {
            return Error(
                StatusCodes.Status400BadRequest,
                "invalid");
        }

        var errors = BlogContentValidator.Validate(
            request.Draft,
            request.IsPublished);

        if (errors.Count != 0)
        {
            return ValidationError(errors);
        }

        var version = request.Draft.Version;

        if (request.ArticleId is null)
        {
            if (!string.IsNullOrEmpty(version))
            {
                return Error(
                    StatusCodes.Status409Conflict,
                    "draft_changed");
            }
        }
        else if (string.IsNullOrWhiteSpace(version) ||
                 version.Length > 128 ||
                 version.Any(char.IsControl))
        {
            return Error(
                StatusCodes.Status409Conflict,
                "draft_changed");
        }

        var token = await GetAccessTokenAsync(http);

        return ToResult(
            await api.SaveArticleAsync(
                token,
                request,
                ct));
    }

    // ---------- Validation helpers ----------

    private static bool ValidVersion(string? version) =>
        !string.IsNullOrWhiteSpace(version) &&
        version.Length <= 128 &&
        !version.Any(char.IsControl);

    private static bool ValidCategoryName(string? name) =>
        !string.IsNullOrWhiteSpace(name) &&
        name.Trim().Length <=
            BlogRules.MaxCategoryNameLength &&
        !name.Any(char.IsControl);

    private static IResult InvalidVersion() =>
        Error(
            StatusCodes.Status409Conflict,
            "draft_changed");

    private static IResult InvalidCategoryName() =>
        Error(
            StatusCodes.Status400BadRequest,
            "invalid_name");

    private static async Task<string>
        GetAccessTokenAsync(HttpContext http) =>
        await http.GetTokenAsync("access_token") ?? "";

    // ---------- Safe browser responses ----------

    private static IResult ToResult<T>(
        ApiResponse<T> result,
        bool allowEmptySuccess = false)
        where T : class
    {
        if (result.Status == ApiStatus.Ok)
        {
            if (result.Value is not null)
                return Results.Ok(result.Value);

            if (allowEmptySuccess)
                return Results.NoContent();

            return Error(
                StatusCodes.Status503ServiceUnavailable,
                "unavailable");
        }

        if (result.Status == ApiStatus.Invalid)
        {
            if (result.Errors is not null &&
                result.Errors.TryGetValue(
                    "General", out var codes) &&
                codes.Length > 0)
            {
                var code = SafeCode(codes[0]);

                var conflict = code is
                    "draft_changed" or
                    "already_published" or
                    "conflict" or
                    "no_draft" or
                    "not_published" or
                    "media_not_ready" or
                    "duplicate_name" or
                    "category_in_use" or
                    "order_changed";

                return Error(
                    conflict
                        ? StatusCodes.Status409Conflict
                        : StatusCodes.Status400BadRequest,
                    code);
            }

            return ValidationError(
                result.Errors ??
                new Dictionary<string, string[]>());
        }

        return result.Status switch
        {
            ApiStatus.NotFound =>
                Error(
                    StatusCodes.Status404NotFound,
                    "not_found"),

            ApiStatus.Denied =>
                Error(
                    StatusCodes.Status403Forbidden,
                    "denied"),

            _ =>
                Error(
                    StatusCodes.Status503ServiceUnavailable,
                    "unavailable")
        };
    }

    private static IResult ValidationError(
        IReadOnlyDictionary<string, string[]> errors)
    {
        // Never forward raw exception messages or arbitrary
        // backend response objects to the browser.
        var safeErrors = errors
            .Where(e =>
                !string.IsNullOrWhiteSpace(e.Key) &&
                e.Key.Length <= 250 &&
                !e.Key.Any(char.IsControl))
            .ToDictionary(
                e => e.Key,
                e => e.Value
                    .Select(SafeCode)
                    .Distinct()
                    .ToArray());

        return Results.Json(
            new
            {
                code = "invalid",
                message = MessageFor("invalid"),
                errors = safeErrors
            },
            statusCode:
                StatusCodes.Status400BadRequest);
    }

    private static string SafeCode(string? code)
    {
        if (string.IsNullOrWhiteSpace(code) ||
            code.Length > 100)
        {
            return "invalid";
        }

        return code.All(c =>
            c is >= 'a' and <= 'z' ||
            c is >= '0' and <= '9' ||
            c == '_')
                ? code
                : "invalid";
    }

    private static IResult Error(
        int statusCode,
        string code) =>
        Results.Json(
            new
            {
                code,
                message = MessageFor(code)
            },
            statusCode: statusCode);

    private static string MessageFor(string code) =>
        code switch
        {
            "auth_required" =>
                "Din session er udløbet. Log ind igen.",

            "denied" =>
                "Du har ikke adgang til denne handling.",

            "invalid_antiforgery" =>
                "Siden er udløbet. Genindlæs siden og prøv igen.",

            "not_found" =>
                "Det ønskede indhold blev ikke fundet.",

            "invalid" =>
                "Kontrollér de indtastede oplysninger.",

            "invalid_paging" =>
                "Den valgte side er ugyldig.",

            "invalid_name" =>
                "Indtast et gyldigt kategorinavn.",

            "invalid_title" =>
                "Indtast en gyldig titel.",

            "invalid_order" =>
                "Den valgte rækkefølge er ugyldig.",

            "duplicate_name" =>
                "Der findes allerede en kategori med dette navn.",

            "category_in_use" =>
                "Kategorien er i brug og kan ikke slettes.",

            "order_changed" =>
                "Rækkefølgen er ændret. Genindlæs siden.",

            "draft_changed" =>
                "Kladden er blevet ændret. Genindlæs siden, før du gemmer igen.",

            "already_published" =>
                "Indholdet er blevet udgivet og kan ikke slettes som kladde.",

            "no_draft" =>
                "Der findes ikke længere en kladde.",

            "not_published" =>
                "Blogindlægget er ikke udgivet.",

            "media_not_ready" =>
                "Billederne er endnu ikke klar til udgivelse.",

            "conflict" =>
                "Indholdet er blevet ændret. Prøv igen.",

            "unavailable" =>
                "Tjenesten er midlertidigt utilgængelig. Prøv igen senere.",

            _ =>
                "Handlingen kunne ikke gennemføres."
        };
}
