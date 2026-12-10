using EmmaLykkeMadBlog.Services.Interfaces;

namespace EmmaLykkeMadBlog.Services;

public sealed class RecipeViewTracker(
    IRecipeApiClient api,
    IVisitorIdService visitors) : IRecipeViewTracker
{
    private static readonly string[] BotWords =
    [
        "bot", "crawl", "spider", "slurp", "preview",
        "headless", "monitor", "facebookexternalhit",
        "curl/", "wget/", "python-requests",
        "go-http-client", "okhttp"
    ];

    public async Task TrackAsync(
        HttpContext http,
        string slug,
        CancellationToken ct)
    {
        if (!HttpMethods.IsGet(http.Request.Method))
            return;

        if (http.Request.Headers["Sec-Purpose"].ToString()
                .Contains("prefetch", StringComparison.OrdinalIgnoreCase) ||
            http.Request.Headers["Purpose"].ToString()
                .Contains("prefetch", StringComparison.OrdinalIgnoreCase))
            return;

        var visitorId = visitors.GetDailyId(http);

        if (visitorId is null)
            return;

        var agent = http.Request.Headers.UserAgent.ToString();

        if (string.IsNullOrWhiteSpace(agent) ||
            BotWords.Any(word => agent.Contains(
                word, StringComparison.OrdinalIgnoreCase)))
            return;

        using var limit =
            CancellationTokenSource.CreateLinkedTokenSource(ct);

        limit.CancelAfter(TimeSpan.FromSeconds(2));

        try
        {
            await api.TrackViewAsync(
                slug, visitorId, limit.Token);
        }
        catch (OperationCanceledException)
            when (!ct.IsCancellationRequested)
        {
            // Statistics must not prevent recipe rendering.
        }
        catch (HttpRequestException)
        {
            // Skip statistics when the API is unavailable.
        }
    }
}
