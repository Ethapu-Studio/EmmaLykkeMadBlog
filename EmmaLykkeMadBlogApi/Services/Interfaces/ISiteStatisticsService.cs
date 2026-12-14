using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Services.Interfaces;

public interface ISiteStatisticsService
{
    // Checks the whole batch first. False when anything is invalid, and then nothing is saved.
    Task<bool> AddBatchAsync(SiteStatisticsBatchRequest request, CancellationToken ct);
}
