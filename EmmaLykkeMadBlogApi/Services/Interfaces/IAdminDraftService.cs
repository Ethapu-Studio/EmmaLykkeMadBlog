using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Services.Interfaces;

public interface IAdminDraftService
{
    Task<AdminDraftListResponse> GetDraftsAsync(
        string? kind,
        string? search,
        int page,
        int pageSize,
        CancellationToken ct);
}
