using EmmaLykkeMadBlog.Services.Interfaces;

namespace EmmaLykkeMadBlog.Services;

// Saves the in-memory statistics counts to the database every few minutes and once more at shutdown.
public class StatisticsFlushService(
    IServiceScopeFactory scopes,
    ILogger<StatisticsFlushService> logger) : BackgroundService
{
    private static readonly TimeSpan FlushInterval = TimeSpan.FromMinutes(3);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(FlushInterval);

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
                await FlushAsync();
        }
        catch (OperationCanceledException)
        {
            // The service is shutting down.
        }

        await FlushAsync();
    }

    private async Task FlushAsync()
    {
        try
        {
            using var scope = scopes.CreateScope();

            await scope.ServiceProvider
                .GetRequiredService<IBlogViewService>()
                .FlushAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogError("Statistics flush failed: {Error}", ex.GetType().Name);
        }
    }
}
