using EmmaLykkeMadBlog.Services.Interfaces;

namespace EmmaLykkeMadBlog.Services;

// Sends the in-memory site statistics to the API every few minutes and once more at shutdown.
public sealed class SiteStatisticsFlushService(
    ISiteStatisticsFlusher flusher,
    ILogger<SiteStatisticsFlushService> logger) : BackgroundService
{
    private static readonly TimeSpan FlushInterval = TimeSpan.FromMinutes(3);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(FlushInterval);

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
                await FlushAsync(stoppingToken);
        }
        catch (OperationCanceledException)
        {
            // The service is shutting down.
        }

        await FlushAsync(CancellationToken.None);
    }

    private async Task FlushAsync(CancellationToken ct)
    {
        try
        {
            await flusher.FlushAsync(ct);
        }
        catch (OperationCanceledException)
        {
            // Shutting down: the counts stay in memory for the final flush.
        }
        catch (Exception ex)
        {
            logger.LogError("Site statistics flush failed: {Error}", ex.GetType().Name);
        }
    }
}
