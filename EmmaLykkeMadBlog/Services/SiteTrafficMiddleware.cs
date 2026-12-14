using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Services;

// Counts page opens by people and requests by crawlers, in memory only.
// Nothing about the visitor is stored or sent: no address, no user agent text and no visitor value.
// It also prepares the daily visitor id (when the visitor accepted statistics) as the recipe pages need it.
public sealed class SiteTrafficMiddleware(
    RequestDelegate next,
    IVisitorIdService visitors,
    ISiteStatisticsCollector collector,
    ILogger<SiteTrafficMiddleware> logger)
{
    // Parts of the site that are never counted as page opens.
    private static readonly string[] ExcludedPrefixes =
    [
        "/admin", "/auth", "/cookies", "/_blazor", "/_framework", "/_content", "/media", "/blog-media"
    ];

    public async Task InvokeAsync(HttpContext context)
    {
        var request = context.Request;

        if (!HttpMethods.IsGet(request.Method))
        {
            await next(context);
            return;
        }

        var isCrawlerFile = IsCrawlerFile(request.Path);
        var isRecipePage = request.Path.StartsWithSegments("/opskrift");
        var isCounted = isCrawlerFile || (!IsExcluded(request.Path) && !IsPrefetch(request));

        var traffic = isCounted
            ? TrafficClassifier.Classify(request.Headers.UserAgent.ToString())
            : default;

        // Recipe pages keep getting the visitor id as before. Other counted pages get it for people only.
        var prepare = isRecipePage ||
            (isCounted && !isCrawlerFile && traffic.Kind == TrafficKind.Person);

        if (prepare)
            visitors.Prepare(context);

        await next(context);

        if (!isCounted) return;

        try
        {
            Record(context, traffic, isCrawlerFile);
        }
        catch (Exception ex)
        {
            // Counting must never break a page.
            logger.LogWarning("Site statistics counting failed: {Error}", ex.GetType().Name);
        }
    }

    private void Record(HttpContext context, TrafficClass traffic, bool isCrawlerFile)
    {
        var response = context.Response;

        // Only successful responses count: not-found pages and errors do not.
        if (response.StatusCode != StatusCodes.Status200OK) return;

        if (traffic.Kind == TrafficKind.Crawler)
        {
            if (isCrawlerFile || IsHtml(response))
                collector.RecordCrawler(traffic.CrawlerName ?? CrawlerCatalog.OtherBotName);

            return;
        }

        // People only count when they open a page.
        if (isCrawlerFile || !IsHtml(response)) return;

        // The owner's own visits are not counted.
        if (context.User.IsInRole("Admin")) return;

        collector.RecordPageView(visitors.GetDailyId(context));
    }

    private static bool IsCrawlerFile(PathString path) =>
        path.Equals("/robots.txt", StringComparison.OrdinalIgnoreCase) ||
        path.Equals("/sitemap.xml", StringComparison.OrdinalIgnoreCase);

    private static bool IsExcluded(PathString path)
    {
        foreach (var prefix in ExcludedPrefixes)
        {
            if (path.StartsWithSegments(prefix, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        // Files such as .css, .js, .webp and .ico are not pages.
        return Path.HasExtension(path.Value);
    }

    private static bool IsPrefetch(HttpRequest request) =>
        request.Headers["Sec-Purpose"].ToString().Contains("prefetch", StringComparison.OrdinalIgnoreCase) ||
        request.Headers["Purpose"].ToString().Contains("prefetch", StringComparison.OrdinalIgnoreCase);

    private static bool IsHtml(HttpResponse response) =>
        response.ContentType?.StartsWith("text/html", StringComparison.OrdinalIgnoreCase) == true;
}
