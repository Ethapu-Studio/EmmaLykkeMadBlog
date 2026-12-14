using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Services.Interfaces;

public interface IAdminStatisticsService
{
    // Null when the period is not one of AdminStatisticsRules.AllowedDays.
    Task<AdminStatisticsResponse?> GetAsync(int days, CancellationToken ct);
}
