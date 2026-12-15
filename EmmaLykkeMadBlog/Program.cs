using EmmaLykkeMadBlog.Components;
using System.Threading.RateLimiting;
using EmmaLykkeMadBlog.Services;
using EmmaLykkeMadBlog.Services.Interfaces;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.RateLimiting;
using EmmaLykkeMadBlog.Endpoints;
using EmmaLykkeMadBlog.Utility.Models;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;
using Microsoft.AspNetCore.Http.Features;

var builder = WebApplication.CreateBuilder(args);


// Allow a complete recipe gallery plus form fields within a bounded request.
const int MaxRequestBytes = RecipeImageSpec.MaxImages * RecipeImageSpec.MaxUploadBytes + 4 * 1024 * 1024;
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = MaxRequestBytes);
builder.Services.Configure<FormOptions>(options => options.MultipartBodyLengthLimit = MaxRequestBytes);

builder.Services.AddHttpContextAccessor();

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// Data Protection: the login cookie is encrypted with these keys.
// In production the key folder must be outside the site folder and survive restarts and deployments.
var dataProtection = builder.Services.AddDataProtection().SetApplicationName("EmmaLykkeMadBlog");
var keyPath = builder.Configuration["DataProtection:KeyPath"];
if (!string.IsNullOrWhiteSpace(keyPath))
{
    dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keyPath));
}

// API client: only the frontend's server talks to the API.
var apiBaseUrl = builder.Configuration["Api:BaseUrl"]
    ?? throw new InvalidOperationException("Api:BaseUrl is not configured.");


// Recipe images are written by the API into this folder. The frontend only reads them (served at /media below).
var mediaRoot = builder.Configuration["Media:RootPath"]
    ?? throw new InvalidOperationException("Media:RootPath is not configured.");
if (!Directory.Exists(mediaRoot))
    throw new InvalidOperationException("The Media:RootPath folder does not exist.");

builder.Services.AddSingleton<OwnerPortraitReader>(_ =>
    new OwnerPortraitReader(
        new PhysicalFileProvider(mediaRoot)));

builder.Services.AddHttpClient<IAdminPortraitApiClient, AdminPortraitApiClient>(client =>
{
    client.BaseAddress = new Uri(apiBaseUrl.TrimEnd('/') + "/");
    client.Timeout = TimeSpan.FromSeconds(60);
    client.MaxResponseContentBufferSize = 1024 * 1024;
})
.ConfigurePrimaryHttpMessageHandler(() =>
    new SocketsHttpHandler { AllowAutoRedirect = false });

builder.Services.AddHttpClient<IAuthApiClient, AuthApiClient>(client =>
{
    client.BaseAddress = new Uri(apiBaseUrl.TrimEnd('/') + "/");
    client.Timeout = TimeSpan.FromSeconds(20);
});


// Recipe data: short timeout, 1 MB response cap, and no redirects so a response can never send the server elsewhere.
builder.Services.AddHttpClient<IRecipeApiClient, RecipeApiClient>(client =>
{
    client.BaseAddress = new Uri(apiBaseUrl.TrimEnd('/') + "/");
    client.Timeout = TimeSpan.FromSeconds(10);
    client.MaxResponseContentBufferSize = 1024 * 1024;
})
.ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });

builder.Services.AddHttpClient<IBlogApiClient, BlogApiClient>(client =>
{
    client.BaseAddress = new Uri(apiBaseUrl.TrimEnd('/') + "/");
    client.Timeout = TimeSpan.FromSeconds(10);
    client.MaxResponseContentBufferSize = 1024 * 1024;
})
.ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });

builder.Services.AddHttpClient<
    EmmaLykkeMadBlog.Services.Interfaces.ISitemapApiClient,
    EmmaLykkeMadBlog.Services.SitemapApiClient>(client =>
{
    client.BaseAddress = new Uri(apiBaseUrl.TrimEnd('/') + "/");
    client.Timeout = TimeSpan.FromSeconds(15);
    client.MaxResponseContentBufferSize =
        EmmaLykkeMadBlog.Utility.Models.SitemapRules.MaxApiResponseBytes;
})
.ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
{
    AllowAutoRedirect = false,
    UseCookies = false
});


// Admin calls: same safety settings as the recipe client. The token is attached per request, not here.
builder.Services.AddHttpClient<IAdminRecipeApiClient, AdminRecipeApiClient>(client =>
{
    client.BaseAddress = new Uri(apiBaseUrl.TrimEnd('/') + "/");
    client.Timeout = TimeSpan.FromSeconds(15);
    client.MaxResponseContentBufferSize = 1024 * 1024;
})
.ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });

builder.Services.AddHttpClient<IAdminBlogApiClient, AdminBlogApiClient>(client =>
{
    client.BaseAddress = new Uri(apiBaseUrl.TrimEnd('/') + "/");
    client.Timeout = TimeSpan.FromSeconds(15);
    client.MaxResponseContentBufferSize = 1024 * 1024;
})
.ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });

builder.Services.AddHttpClient<IAdminDraftApiClient, AdminDraftApiClient>(client =>
{
    client.BaseAddress = new Uri(apiBaseUrl.TrimEnd('/') + "/");
    client.Timeout = TimeSpan.FromSeconds(15);
    client.MaxResponseContentBufferSize = 1024 * 1024;
})
.ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });

builder.Services.AddHttpClient<IAdminTaxonomyApiClient, AdminTaxonomyApiClient>(client =>
{
    client.BaseAddress = new Uri(apiBaseUrl.TrimEnd('/') + "/");
    client.Timeout = TimeSpan.FromSeconds(15);
    client.MaxResponseContentBufferSize = 1024 * 1024;
})
.ConfigurePrimaryHttpMessageHandler(() =>
    new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false
    });

// Statistics popup (administrator only): same safety settings as the other admin clients.
builder.Services.AddHttpClient<IAdminStatisticsApiClient, AdminStatisticsApiClient>(client =>
{
    client.BaseAddress = new Uri(apiBaseUrl.TrimEnd('/') + "/");
    client.Timeout = TimeSpan.FromSeconds(15);
    client.MaxResponseContentBufferSize = 1024 * 1024;
})
.ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false });

// Favorites (signed-in visitors): same safety settings as the admin clients. The token is attached per request.
builder.Services.AddHttpClient<IFavoriteApiClient, FavoriteApiClient>(client =>
{
    client.BaseAddress = new Uri(apiBaseUrl.TrimEnd('/') + "/");
    client.Timeout = TimeSpan.FromSeconds(10);
    client.MaxResponseContentBufferSize = 1024 * 1024;
})
.ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false });

// Anonymous view counting. The visitor service keeps the daily salt in memory, so it must be a singleton.
builder.Services.AddSingleton(TimeProvider.System);

builder.Services.AddHttpClient("WebsitePalette", client =>
{
    client.BaseAddress = new Uri(apiBaseUrl.TrimEnd('/') + "/");
    client.Timeout = TimeSpan.FromSeconds(2);
    client.MaxResponseContentBufferSize = 16384;
})
.ConfigurePrimaryHttpMessageHandler(() =>
    new SocketsHttpHandler { AllowAutoRedirect = false });

builder.Services.AddSingleton<WebsitePaletteClient>();
builder.Services.AddSingleton<CookieConsentService>();
builder.Services.AddSingleton<IVisitorIdService, VisitorIdService>();
builder.Services.AddScoped<IRecipeViewTracker, RecipeViewTracker>();
builder.Services.AddScoped<IBlogViewTracker, BlogViewTracker>();
builder.Services.AddScoped<IFavoriteState, FavoriteState>();
// Site-wide statistics: counted in memory here and sent to the API in batches.
builder.Services.AddHttpClient<ISiteStatisticsApiClient, SiteStatisticsApiClient>(client =>
{
    client.BaseAddress = new Uri(apiBaseUrl.TrimEnd('/') + "/");
    client.Timeout = TimeSpan.FromSeconds(10);
    client.MaxResponseContentBufferSize = 16 * 1024;
})
.ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false });
builder.Services.AddSingleton<ISiteStatisticsCollector, SiteStatisticsCollector>();
builder.Services.AddSingleton<ISiteStatisticsFlusher, SiteStatisticsFlusher>();
builder.Services.AddHostedService<SiteStatisticsFlushService>();

// Login cookie: HttpOnly, Secure, SameSite Lax. It holds the API tokens, encrypted.
builder.Services.AddTransient<AuthCookieEvents>();

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "__Host-emmalykke-auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.ExpireTimeSpan = TimeSpan.FromDays(7);
        options.SlidingExpiration = true;
        options.EventsType = typeof(AuthCookieEvents);
    });

builder.Services.AddAuthorization();
builder.Services.AddCascadingAuthenticationState();

// Rate limiting per visitor address, for login, register, forgot and reset.
builder.Services.AddRateLimiter(options =>
{
    options.AddPolicy("auth", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(5)
            }));

    options.OnRejected = (context, _) =>
    {
        context.HttpContext.Response.Redirect("/?auth=rate-limited");
        return ValueTask.CompletedTask;
    };
});

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    context.Response.Headers["Content-Security-Policy"] = "frame-ancestors 'none'";
    await next();
});

app.UseHttpsRedirection();


// Recipe images: only .webp files from the media folder. Any other file type is not served.
// File names are random and a new upload always gets a new name, so a long cache is safe.
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(mediaRoot),
    RequestPath = MediaUrls.RequestPath,
    ContentTypeProvider = new FileExtensionContentTypeProvider(
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [".webp"] = "image/webp" }),
    ServeUnknownFileTypes = false,
    OnPrepareResponse = context =>
        context.Context.Response.Headers.CacheControl =
            string.Equals(
                context.Context.Request.Path.Value,
                MediaUrls.Main(OwnerPortraitSpec.RelativePath),
                StringComparison.OrdinalIgnoreCase)
                ? "no-cache, must-revalidate"
                : "public, max-age=31536000, immutable"
});


// Everything under /media that was not served above is a plain 404.
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments(MediaUrls.RequestPath))
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        return;
    }
    await next();
});

app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

// Counts page opens and crawler requests in memory. Also prepares the visitor id for recipe pages, as before.
app.UseMiddleware<SiteTrafficMiddleware>();

app.MapStaticAssets();
app.MapAuthEndpoints();
app.MapFavoriteEndpoints();
app.MapConsentEndpoints();
app.MapPortraitEndpoints();
app.MapRecipeCropEndpoints();
app.MapWebsitePaletteEndpoints();
app.MapTaxonomyEndpoints();
app.MapStatisticsEndpoints();
app.MapRecipeReferenceEndpoints();
app.MapBlogEndpoints();
app.MapSitemapEndpoints();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
