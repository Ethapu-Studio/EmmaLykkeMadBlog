using EmmaLykkeMadBlog.Services.Interfaces;

namespace EmmaLykkeMadBlog.Services;

public sealed class BlogViewTracker(
    IBlogApiClient api,
    IVisitorIdService visitors) : IBlogViewTracker
{
    public async Task TrackAsync(HttpContext http, string slug, CancellationToken ct)
    {
        if (!HttpMethods.IsGet(http.Request.Method))
            return;

        if (http.Request.Headers["Sec-Purpose"].ToString()
                .Contains("prefetch", StringComparison.OrdinalIgnoreCase) ||
            http.Request.Headers["Purpose"].ToString()
                .Contains("prefetch", StringComparison.OrdinalIgnoreCase))
            return;

        // The owner's own visits are not counted.
        if (http.User.IsInRole("Admin"))
            return;

        // Only visitors who accepted statistics have a daily id.
        var visitorId = visitors.GetDailyId(http);

        if (visitorId is null)
            return;

        // Crawlers and automated clients are never counted as visitors.
        if (TrafficClassifier.Classify(http.Request.Headers.UserAgent.ToString()).Kind != TrafficKind.Person)
            return;

        using var limit =
            CancellationTokenSource.CreateLinkedTokenSource(ct);

        limit.CancelAfter(TimeSpan.FromSeconds(2));

        try
        {
            await api.TrackViewAsync(slug, visitorId, limit.Token);
        }
        catch (OperationCanceledException)
            when (!ct.IsCancellationRequested)
        {
            // Statistics must not prevent the article from rendering.
        }
        catch (HttpRequestException)
        {
            // Skip statistics when the API is unavailable.
        }
    }
}
