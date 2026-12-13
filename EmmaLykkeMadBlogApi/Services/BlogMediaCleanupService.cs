using EmmaLykkeMadBlog.Infrastructure;
using EmmaLykkeMadBlog.Repositories.Interfaces;
using EmmaLykkeMadBlog.Services.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace EmmaLykkeMadBlog.Services;

/// <summary>
/// Reconciles privately generated blog photographs
/// against committed database references.
///
/// Shared recipe, portrait and original source
/// directories are deliberately excluded.
/// </summary>
public sealed class BlogMediaCleanupService(
    IServiceScopeFactory scopes,
    TimeProvider clock,
    ILogger<BlogMediaCleanupService> logger)
    : BackgroundService
{
    private static readonly TimeSpan Interval =
        TimeSpan.FromDays(1);

    private static readonly TimeSpan StartupDelay =
        TimeSpan.FromMinutes(5);

    private static readonly TimeSpan GeneratedRetention =
        TimeSpan.FromHours(24);

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(
                StartupDelay,
                stoppingToken);

            using var timer = new PeriodicTimer(Interval);

            do
            {
                await RunSafelyAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(
                stoppingToken));
        }
        catch (OperationCanceledException)
            when (stoppingToken.IsCancellationRequested)
        {
            // Normal application shutdown.
        }
    }

    private async Task RunSafelyAsync(
        CancellationToken stoppingToken)
    {
        try
        {
            using var timeout =
                CancellationTokenSource
                    .CreateLinkedTokenSource(stoppingToken);

            timeout.CancelAfter(
                TimeSpan.FromMinutes(2));

            await using var scope =
                scopes.CreateAsyncScope();

            var db = scope.ServiceProvider
                .GetRequiredService<EmmaLykkeMadDbContext>();

            var repository = scope.ServiceProvider
                .GetRequiredService<IBlogRepository>();

            var media = scope.ServiceProvider
                .GetRequiredService<IMediaStorage>();

            var cutoff =
                clock.GetUtcNow().UtcDateTime -
                GeneratedRetention;

            // Acquire the same transaction-level lock
            // used by all blog repository mutations.
            //
            // Use a second database read after acquiring
            // the lock for fresh committed references.
            //
            // The repository transaction itself must
            // not be used for a stale snapshot that
            // predates a concurrent publication.
            var removed = await ReconcileAsync(
                db,
                repository,
                media,
                cutoff,
                timeout.Token);

            if (removed > 0)
            {
                logger.LogInformation(
                    "Removed {Count} obsolete generated blog media files",
                    removed);
            }
        }
        catch (OperationCanceledException)
            when (stoppingToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Cleanup failure must not stop the API.
            // Retaining unused files is preferable
            // to unsafe deletion.
            logger.LogWarning(
                "Blog media cleanup did not complete: {ErrorType}",
                ex.GetType().Name);
        }
    }

    private async Task<int> ReconcileAsync(
        EmmaLykkeMadDbContext db,
        IBlogRepository repository,
        IMediaStorage media,
        DateTime cutoff,
        CancellationToken ct)
    {
        return await repository.ExecuteAsync(
            async token =>
            {
                // A separate read-only context obtains
                // a fresh snapshot after the shared
                // transaction-level lock is acquired.
                await using var readScope =
                    scopes.CreateAsyncScope();

                var reader = readScope.ServiceProvider
                    .GetRequiredService<EmmaLykkeMadDbContext>();

                var paths = await reader.BlogImage
                    .AsNoTracking()
                    .Where(image => image.ImagePath != null)
                    .Select(image => image.ImagePath!)
                    .Distinct()
                    .ToListAsync(token);

                var referenced = paths.ToHashSet(
                    StringComparer.Ordinal);

                token.ThrowIfCancellationRequested();

                return media.ReconcileBlogRenderedImages(
                    referenced,
                    cutoff,
                    token);
            },
            ct);
    }
}
