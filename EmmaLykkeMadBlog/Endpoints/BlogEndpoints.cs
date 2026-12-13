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
        // Public blog photographs are delivered separately
        // from the administrator's private image transfers.
        app.MapGet(
                "/blog-media/{imageId}",
                GetPublishedBlogImageAsync)
            .AllowAnonymous();

        var group = app.MapGroup("/admin/blog-data")
            .RequireAuthorization(
                policy => policy.RequireRole("Admin"))
            .AddEndpointFilter(ProtectRequestAsync);

        // ---------- Private blog image transfers ----------

        group.MapPost(
                "/images/sources",
                UploadBlogImageAsync)
            .RequireRateLimiting("auth")
            .WithMetadata(
                new RequestSizeLimitAttribute(
                    ImageCropSpec.MaxUploadBytes));


        group.MapGet(
            "/images/sources/{sourceId:guid}",
            GetBlogImageSourceAsync);

        group.MapGet(
            "/images/sources/{sourceId:guid}/preview",
            GetBlogImagePreviewAsync);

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

        // Read-only content reference selection.
        group.MapGet(
            "/references/search",
            SearchBlogReferencesAsync);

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

    private static async Task<IResult>
        SearchBlogReferencesAsync(
            HttpContext http,
            IAdminBlogApiClient api,
            CancellationToken ct)
    {
        if (http.Request.QueryString.Value is
            { Length: > 8192 })
        {
            return Error(
                StatusCodes.Status400BadRequest,
                "invalid");
        }

        var query = http.Request.Query;

        // Explicit query parameter allowlist.
        foreach (var key in query.Keys)
        {
            if (!key.Equals(
                    "kind",
                    StringComparison.OrdinalIgnoreCase) &&
                !key.Equals(
                    "search",
                    StringComparison.OrdinalIgnoreCase) &&
                !key.Equals(
                    "excludeArticleId",
                    StringComparison.OrdinalIgnoreCase) &&
                !key.Equals(
                    "selectedId",
                    StringComparison.OrdinalIgnoreCase))
            {
                return Error(
                    StatusCodes.Status400BadRequest,
                    "invalid");
            }
        }

        var kindValues = query["kind"];
        var searchValues = query["search"];
        var excludedValues = query["excludeArticleId"];
        var selectedValues = query["selectedId"];

        if (kindValues.Count != 1 ||
            searchValues.Count > 1 ||
            excludedValues.Count > 1 ||
            selectedValues.Count >
                BlogReferenceSearchRules.MaxSelectedIds)
        {
            return Error(
                StatusCodes.Status400BadRequest,
                "invalid");
        }

        var kind = kindValues.ToString();
        var search = searchValues.ToString();

        int? excludeArticleId = null;

        if (excludedValues.Count == 1)
        {
            if (!int.TryParse(
                    excludedValues[0],
                    System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out var excluded) ||
                excluded <= 0)
            {
                return Error(
                    StatusCodes.Status400BadRequest,
                    "invalid");
            }

            excludeArticleId = excluded;
        }

        var selectedIds = new HashSet<int>();

        foreach (var value in selectedValues)
        {
            if (!int.TryParse(
                    value,
                    System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out var selected) ||
                selected <= 0)
            {
                return Error(
                    StatusCodes.Status400BadRequest,
                    "invalid");
            }

            selectedIds.Add(selected);
        }

        if (!BlogReferenceSearchRules.IsValid(
                kind,
                search,
                excludeArticleId,
                selectedIds))
        {
            return Error(
                StatusCodes.Status400BadRequest,
                "invalid");
        }

        // The browser never receives this token.
        var token = await GetAccessTokenAsync(http);

        return ToResult(
            await api.SearchReferencesAsync(
                token,
                kind,
                search,
                excludeArticleId,
                selectedIds,
                ct));
    }


    // ---------- Private blog media handlers ----------

    private static readonly SemaphoreSlim BlogMediaGate =
        new(1, 1);

    private const int BlogMediaJsonLimit = 65536;

    private const int BlogPreviewByteLimit =
        4 * 1024 * 1024;

    private static async Task<IResult>
        UploadBlogImageAsync(
            HttpContext http,
            IAdminBlogApiClient api,
            CancellationToken ct)
    {
        if (!string.Equals(
                http.Request.ContentType,
                "application/octet-stream",
                StringComparison.OrdinalIgnoreCase))
        {
            return BlogMediaError(
                StatusCodes.Status415UnsupportedMediaType,
                "invalid_image");
        }

        var length = http.Request.ContentLength;

        if (length is null)
        {
            return BlogMediaError(
                StatusCodes.Status411LengthRequired,
                "invalid_image");
        }

        if (length <= 0)
        {
            return BlogMediaError(
                StatusCodes.Status400BadRequest,
                "invalid_image");
        }

        if (length > ImageCropSpec.MaxUploadBytes)
        {
            return BlogMediaError(
                StatusCodes.Status413PayloadTooLarge,
                "too_large");
        }

        if (!await BlogMediaGate.WaitAsync(0, ct))
        {
            http.Response.Headers["Retry-After"] = "2";

            return BlogMediaError(
                StatusCodes.Status429TooManyRequests,
                "media_busy");
        }

        try
        {
            using var timeout =
                CancellationTokenSource
                    .CreateLinkedTokenSource(ct);

            timeout.CancelAfter(
                TimeSpan.FromMinutes(3));

            var token =
                await GetAccessTokenAsync(http);

            using var response =
                await api.UploadBlogImageAsync(
                    token,
                    http.Request.Body,
                    length.Value,
                    timeout.Token);

            if (!response.IsSuccessStatusCode)
            {
                return await BlogMediaApiErrorAsync(
                    http,
                    response,
                    timeout.Token);
            }

            var source =
                await ReadBlogMediaJsonAsync<
                    AdminBlogImageSourceResponse>(
                    response,
                    timeout.Token);

            if (source is null ||
                source.Id == Guid.Empty ||
                source.CreatedAt == default ||
                !ImageCropSpec.ValidSourceDimensions(
                    source.Width,
                    source.Height))
            {
                return BlogMediaError(
                    StatusCodes.Status503ServiceUnavailable,
                    "upload_uncertain");
            }

            return Results.Ok(source);
        }
        catch (OperationCanceledException)
            when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (
            ex is HttpRequestException or
            IOException or
            System.Text.Json.JsonException or
            InvalidOperationException or
            OperationCanceledException)
        {
            // Registration may have completed before
            // the transport failed. Never retry automatically.
            return BlogMediaError(
                StatusCodes.Status503ServiceUnavailable,
                "upload_uncertain");
        }
        finally
        {
            BlogMediaGate.Release();
        }
    }

    private static Task<IResult>
        GetBlogImageSourceAsync(
            Guid sourceId,
            HttpContext http,
            IAdminBlogApiClient api,
            CancellationToken ct)
    {
        if (sourceId == Guid.Empty)
        {
            return Task.FromResult(
                BlogMediaError(
                    StatusCodes.Status404NotFound,
                    "not_found"));
        }

        return TransferBlogImageAsync(
            http,
            (token, cancellationToken) =>
                api.OpenBlogImageSourceAsync(
                    token,
                    sourceId,
                    cancellationToken),
            ImageCropSpec.MaxStoredSourceBytes,
            ct);
    }

    private static Task<IResult>
        GetBlogImagePreviewAsync(
            Guid sourceId,
            HttpContext http,
            IAdminBlogApiClient api,
            CancellationToken ct)
    {
        if (sourceId == Guid.Empty)
        {
            return Task.FromResult(
                BlogMediaError(
                    StatusCodes.Status404NotFound,
                    "not_found"));
        }

        var query = http.Request.Query;

        // Require exactly the four crop parameters.
        if (query.Count != 4 ||
            !query.TryGetValue("format", out var formats) ||
            !query.TryGetValue("centerX", out var centersX) ||
            !query.TryGetValue("centerY", out var centersY) ||
            !query.TryGetValue("zoom", out var zooms) ||
            formats.Count != 1 ||
            centersX.Count != 1 ||
            centersY.Count != 1 ||
            zooms.Count != 1)
        {
            return Task.FromResult(
                BlogMediaError(
                    StatusCodes.Status400BadRequest,
                    "invalid_crop"));
        }

        var culture =
            System.Globalization.CultureInfo.InvariantCulture;

        var numberStyle =
            System.Globalization.NumberStyles.Float;

        if (!int.TryParse(
                formats[0],
                System.Globalization.NumberStyles.None,
                culture,
                out var formatValue) ||

            !Enum.IsDefined(
                (BlogImageFormat)formatValue) ||

            !double.TryParse(
                centersX[0],
                numberStyle,
                culture,
                out var centerX) ||

            !double.TryParse(
                centersY[0],
                numberStyle,
                culture,
                out var centerY) ||

            !double.TryParse(
                zooms[0],
                numberStyle,
                culture,
                out var zoom))
        {
            return Task.FromResult(
                BlogMediaError(
                    StatusCodes.Status400BadRequest,
                    "invalid_crop"));
        }

        var crop = new ImageCrop(
            centerX,
            centerY,
            zoom);

        if (!crop.IsValid())
        {
            return Task.FromResult(
                BlogMediaError(
                    StatusCodes.Status400BadRequest,
                    "invalid_crop"));
        }

        return TransferBlogImageAsync(
            http,
            (token, cancellationToken) =>
                api.OpenBlogImagePreviewAsync(
                    token,
                    sourceId,
                    (BlogImageFormat)formatValue,
                    crop,
                    cancellationToken),
            BlogPreviewByteLimit,
            ct);
    }

    // ---------- Bounded image streaming ----------

    private static async Task<IResult>
        TransferBlogImageAsync(
            HttpContext http,
            Func<string, CancellationToken,
                Task<HttpResponseMessage>> open,
            long maximumBytes,
            CancellationToken ct)
    {
        if (!await BlogMediaGate.WaitAsync(0, ct))
        {
            http.Response.Headers["Retry-After"] = "2";

            return BlogMediaError(
                StatusCodes.Status429TooManyRequests,
                "media_busy");
        }

        try
        {
            using var timeout =
                CancellationTokenSource
                    .CreateLinkedTokenSource(ct);

            timeout.CancelAfter(
                TimeSpan.FromMinutes(2));

            var token =
                await GetAccessTokenAsync(http);

            using var upstream =
                await open(token, timeout.Token);

            if (!upstream.IsSuccessStatusCode)
            {
                return await BlogMediaApiErrorAsync(
                    http,
                    upstream,
                    timeout.Token);
            }

            if (upstream.StatusCode !=
                    System.Net.HttpStatusCode.OK ||

                !string.Equals(
                    upstream.Content.Headers.ContentType?.MediaType,
                    "image/webp",
                    StringComparison.OrdinalIgnoreCase))
            {
                return BlogMediaError(
                    StatusCodes.Status503ServiceUnavailable,
                    "source_unavailable");
            }

            var length =
                upstream.Content.Headers.ContentLength;

            if (length is <= 0 ||
                length > maximumBytes)
            {
                return BlogMediaError(
                    StatusCodes.Status503ServiceUnavailable,
                    "source_unavailable");
            }

            await using var source =
                await upstream.Content.ReadAsStreamAsync(
                    timeout.Token);

            // Validate WebP container signature.
            var signature = new byte[12];

            // Use positional arguments for the stream
            // overload to avoid parameter-name mismatches.
            var signatureRead =
                await source.ReadAtLeastAsync(
                    signature.AsMemory(),
                    signature.Length,
                    false,
                    timeout.Token);

            if (signatureRead != signature.Length ||
                signature[0] != (byte)'R' ||
                signature[1] != (byte)'I' ||
                signature[2] != (byte)'F' ||
                signature[3] != (byte)'F' ||
                signature[8] != (byte)'W' ||
                signature[9] != (byte)'E' ||
                signature[10] != (byte)'B' ||
                signature[11] != (byte)'P')
            {
                return BlogMediaError(
                    StatusCodes.Status503ServiceUnavailable,
                    "source_unavailable");
            }

            // RIFF size excludes its eight-byte header.
            var declaredLength =
                (long)System.Buffers.Binary.BinaryPrimitives
                    .ReadUInt32LittleEndian(
                        signature.AsSpan(4, 4)) + 8;

            if (declaredLength < 12 ||
                declaredLength > maximumBytes ||
                (length.HasValue &&
                    length.Value != declaredLength))
            {
                return BlogMediaError(
                    StatusCodes.Status503ServiceUnavailable,
                    "source_unavailable");
            }

            var response = http.Response;

            response.StatusCode =
                StatusCodes.Status200OK;

            response.ContentType = "image/webp";
            response.ContentLength = declaredLength;

            response.Headers["Accept-Ranges"] =
                "none";

            // Private response headers are inherited
            // from ProtectRequestAsync.

            await response.Body.WriteAsync(
                signature.AsMemory(),
                timeout.Token);

            var buffer =
                System.Buffers.ArrayPool<byte>
                    .Shared.Rent(81920);

            try
            {
                long transferred = signature.Length;

                while (true)
                {
                    var read = await source.ReadAsync(
                        buffer.AsMemory(),
                        timeout.Token);

                    if (read == 0)
                    {
                        break;
                    }

                    if (transferred + read >
                            maximumBytes ||
                        transferred + read >
                            declaredLength)
                    {
                        http.Abort();

                        return Results.Empty;
                    }

                    await response.Body.WriteAsync(
                        buffer.AsMemory(0, read),
                        timeout.Token);

                    transferred += read;
                }

                if (transferred != declaredLength)
                {
                    http.Abort();

                    return Results.Empty;
                }

                await response.Body.FlushAsync(
                    timeout.Token);

                return Results.Empty;
            }
            finally
            {
                System.Buffers.ArrayPool<byte>
                    .Shared.Return(
                        buffer,
                        clearArray: true);
            }
        }
        catch (OperationCanceledException)
            when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (
            ex is HttpRequestException or
            IOException or
            InvalidOperationException or
            OperationCanceledException)
        {
            if (http.Response.HasStarted)
            {
                http.Abort();

                return Results.Empty;
            }

            http.Response.ContentLength = null;
            http.Response.ContentType = null;

            return BlogMediaError(
                StatusCodes.Status503ServiceUnavailable,
                "source_unavailable");
        }
        finally
        {
            BlogMediaGate.Release();
        }
    }

    // ---------- Bounded JSON and error mapping ----------

    private static async Task<T?>
        ReadBlogMediaJsonAsync<T>(
            HttpResponseMessage response,
            CancellationToken ct)
        where T : class
    {
        var mediaType =
            response.Content.Headers.ContentType?.MediaType;

        if (!string.Equals(
                mediaType,
                "application/json",
                StringComparison.OrdinalIgnoreCase) &&

            !string.Equals(
                mediaType,
                "application/problem+json",
                StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (response.Content.Headers.ContentLength >
            BlogMediaJsonLimit)
        {
            return null;
        }

        await using var stream =
            await response.Content.ReadAsStreamAsync(ct);

        using var buffer = new MemoryStream();

        var chunk = new byte[4096];

        while (true)
        {
            var read = await stream.ReadAsync(
                chunk.AsMemory(),
                ct);

            if (read == 0)
            {
                break;
            }

            if (buffer.Length + read >
                BlogMediaJsonLimit)
            {
                return null;
            }

            buffer.Write(chunk, 0, read);
        }

        buffer.Position = 0;

        return await System.Text.Json.JsonSerializer
            .DeserializeAsync<T>(
                buffer,
                new System.Text.Json.JsonSerializerOptions(
                    System.Text.Json.JsonSerializerDefaults.Web),
                ct);
    }

    private sealed record BlogMediaErrorResponse(
        string? Code);

    private static async Task<IResult>
        BlogMediaApiErrorAsync(
            HttpContext http,
            HttpResponseMessage response,
            CancellationToken ct)
    {
        var status = (int)response.StatusCode;

        if (status is 401 or 403)
        {
            return BlogMediaError(
                status,
                "denied");
        }

        if (status == 404)
        {
            return BlogMediaError(
                status,
                "source_unavailable");
        }

        if (status == 413)
        {
            return BlogMediaError(
                status,
                "too_large");
        }

        if (status == 415)
        {
            return BlogMediaError(
                status,
                "invalid_image");
        }

        if (status == 429)
        {
            http.Response.Headers["Retry-After"] = "2";

            return BlogMediaError(
                status,
                "media_busy");
        }

        if (status == 400)
        {
            BlogMediaErrorResponse? error = null;

            try
            {
                error =
                    await ReadBlogMediaJsonAsync<
                        BlogMediaErrorResponse>(
                            response,
                            ct);
            }
            catch (System.Text.Json.JsonException)
            {
                // Never expose malformed API content.
            }

            var code = error?.Code switch
            {
                "invalid_image" => "invalid_image",
                "invalid_crop" => "invalid_crop",
                "image_too_large" => "image_too_large",
                "too_large" => "too_large",
                _ => "invalid"
            };

            return BlogMediaError(
                status,
                code);
        }

        return BlogMediaError(
            StatusCodes.Status503ServiceUnavailable,
            HttpMethods.IsPost(http.Request.Method)
                ? "upload_uncertain"
                : "unavailable");
    }

    private static IResult BlogMediaError(
        int status,
        string code)
    {
        var message = code switch
        {
            "invalid_image" =>
                "V\u00e6lg et gyldigt billede i JPEG-, PNG- eller WebP-format.",

            "invalid_crop" =>
                "Besk\u00e6ringen er ugyldig. Just\u00e9r billedet og pr\u00f8v igen.",

            "image_too_large" =>
                "Billedets opl\u00f8sning er for stor.",

            "too_large" =>
                "Billedet m\u00e5 h\u00f8jst fylde 50 MB.",

            "media_busy" =>
                "Der arbejdes allerede med et billede. Pr\u00f8v igen om lidt.",

            "source_unavailable" or "not_found" =>
                "Billedet kunne ikke findes eller indl\u00e6ses.",

            "denied" =>
                "Du har ikke adgang. Log ind igen.",

            "upload_uncertain" =>
                "Upload kunne ikke bekr\u00e6ftes. V\u00e6lg billedet igen, hvis det ikke blev tilf\u00f8jet.",

            "invalid" =>
                "Foresp\u00f8rgslen er ugyldig.",

            _ =>
                "Billedet kunne ikke indl\u00e6ses. Pr\u00f8v igen."
        };

        return Results.Json(
            new { code, message },
            statusCode: status);
    }


    // ---------- Published blog media delivery ----------

    private static readonly SemaphoreSlim
        PublishedBlogMediaGate = new(8, 8);

    private static readonly
        System.Text.RegularExpressions.Regex
        PublishedBlogImageIdShape = new(
            @"\A[0-9a-f]{32}(?:-640)?\.webp\z",
            System.Text.RegularExpressions
                .RegexOptions.Compiled |
            System.Text.RegularExpressions
                .RegexOptions.CultureInvariant);

    private const int MaxPublishedBlogMainBytes =
        20 * 1024 * 1024;

    private const int MaxPublishedBlogThumbnailBytes =
        4 * 1024 * 1024;

    private static async Task<IResult>
        GetPublishedBlogImageAsync(
            string imageId,
            HttpContext http,
            IBlogApiClient api,
            CancellationToken ct)
    {
        var response = http.Response;

        // A later request must recheck publication state.
        // Do not expose private paths or cache draft images.
        response.Headers["Cache-Control"] =
            "no-store, max-age=0";

        response.Headers["X-Content-Type-Options"] =
            "nosniff";

        response.Headers["Cross-Origin-Resource-Policy"] =
            "same-origin";

        response.Headers["Accept-Ranges"] =
            "none";

        if (string.IsNullOrEmpty(imageId) ||
            !PublishedBlogImageIdShape.IsMatch(imageId))
        {
            return Results.NotFound();
        }

        if (!await PublishedBlogMediaGate.WaitAsync(0, ct))
        {
            response.Headers["Retry-After"] = "2";

            return Results.StatusCode(
                StatusCodes.Status429TooManyRequests);
        }

        try
        {
            using var timeout =
                CancellationTokenSource
                    .CreateLinkedTokenSource(ct);

            // Covers both upstream retrieval and delivery
            // to the visitor, including slow connections.
            timeout.CancelAfter(
                TimeSpan.FromMinutes(2));

            using var upstream =
                await api.OpenPublishedImageAsync(
                    imageId,
                    timeout.Token);

            if (upstream.StatusCode ==
                System.Net.HttpStatusCode.NotFound)
            {
                return Results.NotFound();
            }

            if (upstream.StatusCode ==
                System.Net.HttpStatusCode.TooManyRequests)
            {
                response.Headers["Retry-After"] = "2";

                return Results.StatusCode(
                    StatusCodes.Status429TooManyRequests);
            }

            // Do not relay redirects, arbitrary bodies,
            // cookies, authentication challenges or headers.
            if (upstream.StatusCode !=
                    System.Net.HttpStatusCode.OK ||
                !string.Equals(
                    upstream.Content.Headers.ContentType?.MediaType,
                    "image/webp",
                    StringComparison.OrdinalIgnoreCase) ||
                upstream.Content.Headers.ContentEncoding.Count != 0)
            {
                return Results.StatusCode(
                    StatusCodes.Status503ServiceUnavailable);
            }

            var maximumBytes =
                imageId.EndsWith(
                    "-640.webp",
                    StringComparison.Ordinal)
                    ? MaxPublishedBlogThumbnailBytes
                    : MaxPublishedBlogMainBytes;

            var length =
                upstream.Content.Headers.ContentLength;

            if (length is null ||
                length < 12 ||
                length > maximumBytes)
            {
                return Results.StatusCode(
                    StatusCodes.Status503ServiceUnavailable);
            }

            await using var source =
                await upstream.Content.ReadAsStreamAsync(
                    timeout.Token);

            // Validate the WebP container before sending
            // any photograph bytes to the browser.
            var signature = new byte[12];

            var signatureRead =
                await source.ReadAtLeastAsync(
                    signature.AsMemory(),
                    signature.Length,
                    false,
                    timeout.Token);

            if (signatureRead != signature.Length ||
                signature[0] != (byte)'R' ||
                signature[1] != (byte)'I' ||
                signature[2] != (byte)'F' ||
                signature[3] != (byte)'F' ||
                signature[8] != (byte)'W' ||
                signature[9] != (byte)'E' ||
                signature[10] != (byte)'B' ||
                signature[11] != (byte)'P')
            {
                return Results.StatusCode(
                    StatusCodes.Status503ServiceUnavailable);
            }

            var declaredLength =
                (long)System.Buffers.Binary.BinaryPrimitives
                    .ReadUInt32LittleEndian(
                        signature.AsSpan(4, 4)) + 8;

            if (declaredLength != length.Value ||
                declaredLength > maximumBytes)
            {
                return Results.StatusCode(
                    StatusCodes.Status503ServiceUnavailable);
            }

            var buffer =
                System.Buffers.ArrayPool<byte>
                    .Shared.Rent(81920);

            try
            {
                response.StatusCode =
                    StatusCodes.Status200OK;

                response.ContentType = "image/webp";

                response.ContentLength =
                    declaredLength;

                await response.Body.WriteAsync(
                    signature.AsMemory(),
                    timeout.Token);

                long transferred = signature.Length;

                while (transferred < declaredLength)
                {
                    var remaining =
                        declaredLength - transferred;

                    var count = (int)Math.Min(
                        buffer.Length,
                        remaining);

                    var read = await source.ReadAsync(
                        buffer.AsMemory(0, count),
                        timeout.Token);

                    if (read == 0)
                    {
                        http.Abort();

                        return Results.Empty;
                    }

                    await response.Body.WriteAsync(
                        buffer.AsMemory(0, read),
                        timeout.Token);

                    transferred += read;
                }

                // Reject an inconsistent upstream body.
                var unexpectedByte =
                    await source.ReadAsync(
                        buffer.AsMemory(0, 1),
                        timeout.Token);

                if (unexpectedByte != 0)
                {
                    http.Abort();

                    return Results.Empty;
                }

                await response.Body.FlushAsync(
                    timeout.Token);

                return Results.Empty;
            }
            finally
            {
                System.Buffers.ArrayPool<byte>
                    .Shared.Return(
                        buffer,
                        clearArray: true);
            }
        }
        catch (OperationCanceledException)
            when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (
            ex is HttpRequestException or
            IOException or
            InvalidOperationException or
            ArgumentException or
            OperationCanceledException)
        {
            if (response.HasStarted)
            {
                http.Abort();

                return Results.Empty;
            }

            response.ContentLength = null;
            response.ContentType = null;

            return Results.StatusCode(
                StatusCodes.Status503ServiceUnavailable);
        }
        finally
        {
            PublishedBlogMediaGate.Release();
        }
    }
}
