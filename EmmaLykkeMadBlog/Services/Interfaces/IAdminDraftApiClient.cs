using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Services.Interfaces;

public interface IAdminDraftApiClient
{
    Task<ApiResponse<AdminDraftListResponse>>
        GetDraftsAsync(
            string accessToken,
            string? kind,
            string? search,
            int page,
            int pageSize,
            CancellationToken ct);

    Task<ApiResponse<object>>
        DeleteDraftAsync(
            string accessToken,
            AdminDraftDeleteRequest request,
            CancellationToken ct);
}
