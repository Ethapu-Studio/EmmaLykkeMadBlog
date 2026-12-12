using System.Globalization;
using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Services;

// Server-side client. The access token is attached
// only to the backend request by ApiClientBase.
public sealed class AdminDraftApiClient(
    HttpClient http,
    ILogger<AdminDraftApiClient> logger)
    : ApiClientBase(http, logger), IAdminDraftApiClient
{
    public Task<ApiResponse<AdminDraftListResponse>>
        GetDraftsAsync(
            string accessToken,
            string? kind,
            string? search,
            int page,
            int pageSize,
            CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(accessToken))
        {
            return Task.FromResult(
                new ApiResponse<AdminDraftListResponse>(
                    ApiStatus.Denied));
        }

        if (!AdminDraftRules.Valid(
            kind, search, page, pageSize))
        {
            return Task.FromResult(
                new ApiResponse<AdminDraftListResponse>(
                    ApiStatus.Invalid));
        }

        var parameters = new List<string>
        {
            "page=" + page.ToString(
                CultureInfo.InvariantCulture),

            "pageSize=" + pageSize.ToString(
                CultureInfo.InvariantCulture)
        };

        if (!string.IsNullOrWhiteSpace(kind))
        {
            parameters.Add(
                "kind=" +
                Uri.EscapeDataString(kind));
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            parameters.Add(
                "search=" +
                Uri.EscapeDataString(search.Trim()));
        }

        var url = "api/admin/drafts?" +
            string.Join("&", parameters);

        return SendAsync<AdminDraftListResponse>(
            HttpMethod.Get,
            "admin.drafts.list",
            url,
            accessToken,
            null,
            ct,
            useStructuredErrors: true);
    }

    public Task<ApiResponse<object>>
        DeleteDraftAsync(
            string accessToken,
            AdminDraftDeleteRequest request,
            CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(accessToken))
        {
            return Task.FromResult(
                new ApiResponse<object>(
                    ApiStatus.Denied));
        }

        if (!AdminDraftDeleteRules.Valid(request))
        {
            return Task.FromResult(
                new ApiResponse<object>(
                    ApiStatus.Invalid));
        }

        return SendAsync<object>(
            HttpMethod.Post,
            "admin.drafts.delete",
            "api/admin/drafts/delete",
            accessToken,
            request,
            ct,
            useStructuredErrors: true,
            allowEmptySuccess: true);
    }
}
