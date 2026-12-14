using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Services.Interfaces;

namespace EmmaLykkeMadBlog.Services;

public sealed class SiteStatisticsFlusher(
    ISiteStatisticsCollector collector,
    IServiceScopeFactory scopes,
    ILogger<SiteStatisticsFlusher> logger) : ISiteStatisticsFlusher
{
    // One flush at a time, so the timer and a button can never send the same counts twice.
    private readonly SemaphoreSlim gate = new(1, 1);

    public async Task<bool> FlushAsync(CancellationToken ct)
    {
        await gate.WaitAsync(ct);

        try
        {
            var batch = collector.Drain();
            if (batch is null) return true;

            try
            {
                using var scope = scopes.CreateScope();
                var api = scope.ServiceProvider.GetRequiredService<ISiteStatisticsApiClient>();
                var status = await api.SendSiteVisitsAsync(batch, ct);

                if (status == ApiStatus.Ok)
                {
                    logger.LogInformation(
                        "Site statistics sent: {Days} day(s), {PageViews} page views, {Consented} consented, {NewUnique} new unique, {Crawlers} crawler requests",
                        batch.Days.Count,
                        batch.Days.Sum(d => d.PageViews),
                        batch.Days.Sum(d => d.ConsentedPageViews),
                        batch.Days.Sum(d => d.NewUniqueVisitors),
                        batch.Days.Sum(d => d.Crawlers.Sum(c => c.Requests)));
                    return true;
                }

                collector.Restore(batch);
                logger.LogWarning("Statistics batch was not accepted ({Status}); the counts are kept for the next try", status);
                return false;
            }
            catch (Exception ex)
            {
                collector.Restore(batch);
                logger.LogWarning("Statistics batch was not sent ({Error}); the counts are kept for the next try", ex.GetType().Name);
                return false;
            }
        }
        finally
        {
            gate.Release();
        }
    }
}
