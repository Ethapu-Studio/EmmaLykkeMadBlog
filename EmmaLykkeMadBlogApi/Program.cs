using EmmaLykkeMadBlog.Infrastructure;
using EmmaLykkeMadBlog.Infrastructure.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using EmmaLykkeMadBlog.Infrastructure.Email;
using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Repositories;
using EmmaLykkeMadBlog.Repositories.Interfaces;
using EmmaLykkeMadBlog.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using System.Security.Claims;
using System.Threading.RateLimiting;
using EmmaLykkeMadBlog.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using EmmaLykkeMadBlog.Infrastructure.Media;

var builder = WebApplication.CreateBuilder(args);

if (!builder.Environment.IsDevelopment() &&
    !builder.Environment.IsEnvironment("Testing"))
{
    var secretsPath = Environment.GetEnvironmentVariable("SECRETS_PATH")
        ?? @"C:\Secrets\EmmaLykkeMadBlog\secrets.json";

    builder.Configuration.AddJsonFile(
        secretsPath,
        optional: false,
        reloadOnChange: true);
}

// Controllers and OpenAPI
builder.Services.AddControllers();
builder.Services.AddOpenApi();

// Email
builder.Services.Configure<SmtpOptions>(
    builder.Configuration.GetSection(SmtpOptions.SectionName));

builder.Services.AddTransient<IEmailSender, SmtpEmailSender>();

// CORS
var allowedOrigins = builder.Configuration
    .GetSection("Cors:AllowedOrigins")
    .Get<string[]>()
    ?? throw new InvalidOperationException(
        "Cors:AllowedOrigins is not configured.");

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.WithOrigins(allowedOrigins)
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials());
});

// Database
builder.Services.AddDbContext<EmmaLykkeMadDbContext>(options =>
    options.UseNpgsql(
        builder.Configuration.GetConnectionString("DefaultConnection"),
        npgsql => npgsql.EnableRetryOnFailure()));

// Authentication
builder.Services
    .AddAuthentication(IdentityConstants.BearerScheme)
    .AddBearerToken(IdentityConstants.BearerScheme, options =>
    {
        options.BearerTokenExpiration = TimeSpan.FromMinutes(15);
        options.RefreshTokenExpiration = TimeSpan.FromDays(7);
    });

builder.Services.AddAuthorizationBuilder()
    .AddPolicy(
        AppPolicies.AdminOnly,
        policy => policy
            .RequireAuthenticatedUser()
            .AddRequirements(new AdminRequirement()));

// The check behind AdminOnly: runs on every admin request and loads the user from the database.
builder.Services.AddScoped<IAuthorizationHandler, AdminAuthorizationHandler>();

// Admin endpoints: at most 60 requests a minute per user.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    // Favorites: at most 120 requests a minute per signed-in user.
    options.AddPolicy("favorites", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "anonymous",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 120, Window = TimeSpan.FromMinutes(1) }));

    options.AddPolicy("admin", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "anonymous",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 60, Window = TimeSpan.FromMinutes(1) }));
});

// Identity
builder.Services
    .AddIdentityCore<AppUser>(options =>
    {
        options.User.RequireUniqueEmail = true;
        options.SignIn.RequireConfirmedEmail = true;

        // Length matters more than complexity rules.
        options.Password.RequiredLength = 7;
        options.Password.RequireDigit = false;
        options.Password.RequireLowercase = false;
        options.Password.RequireUppercase = false;
        options.Password.RequireNonAlphanumeric = false;

        options.Lockout.AllowedForNewUsers = true;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan =
            TimeSpan.FromMinutes(15);
    })
    .AddRoles<IdentityRole<Guid>>()
    .AddEntityFrameworkStores<EmmaLykkeMadDbContext>()
    .AddSignInManager()
    .AddDefaultTokenProviders();

// Confirmation and reset links stop working after two hours.
builder.Services.Configure<DataProtectionTokenProviderOptions>(options =>
    options.TokenLifespan = TimeSpan.FromHours(2));

// Data Protection: tokens and email links are protected with these keys.
// In production the key folder must be outside the site folder and survive restarts and deployments.
var dataProtection = builder.Services.AddDataProtection().SetApplicationName("EmmaLykkeMadBlogApi");
var keyPath = builder.Configuration["DataProtection:KeyPath"];
if (!string.IsNullOrWhiteSpace(keyPath))
{
    dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keyPath));
}

// Account services
builder.Services.AddOptions<AuthOptions>()
    .Bind(builder.Configuration.GetSection(AuthOptions.SectionName))
    .Validate(
        options => builder.Environment.IsDevelopment()
            ? options.HasValidDevelopmentFrontendBaseUrl()
            : options.HasValidFrontendBaseUrl(),
        builder.Environment.IsDevelopment()
            ? "Auth:FrontendBaseUrl must be https://localhost:6001 in Development"
            : ("Auth:FrontendBaseUrl must be " + EmmaLykkeMadBlog.Utility.Models.PublicWebsiteUrls.Origin))
    .ValidateOnStart();
builder.Services.AddMemoryCache();
builder.Services.AddScoped<IWebsiteSettingsRepository, WebsiteSettingsRepository>();
builder.Services.AddScoped<IWebsiteSettingsService, WebsiteSettingsService>();
builder.Services.TryAddSingleton(TimeProvider.System);
builder.Services.AddScoped<IAccountEmailService, AccountEmailService>();
builder.Services.AddScoped<IAccountRepository, AccountRepository>();
builder.Services.AddScoped<IAccountService, AccountService>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IRecipeRepository, RecipeRepository>();
builder.Services.AddScoped<IRecipeService, RecipeService>();
builder.Services.AddScoped<IRecipeViewService, RecipeViewService>();
builder.Services.AddScoped<IRecipeViewRepository, RecipeViewRepository>();
builder.Services.AddScoped<IFavoriteService, FavoriteService>();
builder.Services.AddScoped<IFavoriteRepository, FavoriteRepository>();
builder.Services.AddSingleton<IRecipeViewBuffer, RecipeViewBuffer>();
builder.Services.AddHostedService<RecipeViewFlushService>();
builder.Services.AddScoped<IPopularRecipeService, PopularRecipeService>();
builder.Services.AddScoped<IPopularRecipeRepository, PopularRecipeRepository>();
builder.Services.AddHostedService<PopularRecipeJob>();
builder.Services.AddScoped<IAdminRecipeService, AdminRecipeService>();
builder.Services.AddScoped<IAdminRecipeRepository, AdminRecipeRepository>();
builder.Services.AddScoped<IAdminTaxonomyRepository, AdminTaxonomyRepository>();
builder.Services.AddScoped<IAdminTaxonomyService, AdminTaxonomyService>();

builder.Services.AddScoped<IBlogRepository, BlogRepository>();
builder.Services.AddScoped<EmmaLykkeMadBlog.Repositories.Interfaces.ISitemapRepository, EmmaLykkeMadBlog.Repositories.SitemapRepository>();
builder.Services.AddScoped<IBlogService, BlogService>();
builder.Services.AddScoped<IAdminBlogService, AdminBlogService>();
builder.Services.AddScoped<IBlogPublicationMediaService, BlogPublicationMediaService>();
builder.Services.AddScoped<IAdminBlogImageService, AdminBlogImageService>();
builder.Services.AddScoped<IAdminDraftService, AdminDraftService>();
builder.Services.AddScoped<IBlogViewService, BlogViewService>();
builder.Services.AddScoped<IBlogViewRepository, BlogViewRepository>();
builder.Services.AddSingleton<IBlogViewBuffer, BlogViewBuffer>();
builder.Services.AddHostedService<StatisticsFlushService>();
builder.Services.AddScoped<ISiteStatisticsService, SiteStatisticsService>();
builder.Services.AddScoped<ISiteStatisticsRepository, SiteStatisticsRepository>();
builder.Services.AddScoped<IAdminStatisticsService, AdminStatisticsService>();
builder.Services.AddScoped<IAdminStatisticsRepository, AdminStatisticsRepository>();

// Recipe images: where they are stored, how they are checked, and the service behind the image endpoints.
builder.Services.Configure<MediaOptions>(builder.Configuration.GetSection(MediaOptions.SectionName));
if (string.IsNullOrWhiteSpace(builder.Configuration["Media:RootPath"]))
    throw new InvalidOperationException("Media:RootPath is not configured.");

builder.Services.AddSingleton<IImageProcessor, SkiaImageProcessor>();
builder.Services.AddSingleton<IMediaStorage, FileMediaStorage>();
builder.Services.AddScoped<IRecipeImageService, RecipeImageService>();
builder.Services.AddScoped<IRecipeImageRepository, RecipeImageRepository>();

var app = builder.Build();

// Opens the media folder now, so a wrong path stops the API at startup instead of at the first upload.
app.Services.GetRequiredService<IMediaStorage>();

// OpenAPI
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();

    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/openapi/v1.json", "EmmaLykkeMadBlog API");
    });
}

// Middleware
app.UseHttpsRedirection();

app.UseRouting();

app.UseCors();

app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

// Controllers
app.MapControllers();

app.Run();
