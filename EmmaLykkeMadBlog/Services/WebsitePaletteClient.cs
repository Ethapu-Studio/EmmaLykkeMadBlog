using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Services;

public sealed class WebsitePaletteClient(
    IHttpClientFactory clients,
    TimeProvider clock,
    ILogger<WebsitePaletteClient> logger)
{
    private readonly SemaphoreSlim gate = new(1, 1);

    private WebsitePalette palette = WebsitePalette.Default;
    private DateTimeOffset expiresAt = DateTimeOffset.MinValue;

    public async Task<WebsitePalette> GetAsync(
        CancellationToken ct = default)
    {
        await gate.WaitAsync(ct);

        try
        {
            if (clock.GetUtcNow() < expiresAt)
                return palette;

            using var http = clients.CreateClient("WebsitePalette");

            try
            {
                var result = await http.GetFromJsonAsync<WebsitePalette>(
                    "api/website/palette", ct);

                if (result is not null && result.IsValid())
                {
                    palette = result;
                    expiresAt = clock.GetUtcNow().AddSeconds(60);
                }
                else
                {
                    expiresAt = clock.GetUtcNow().AddSeconds(10);
                }
            }
            catch (Exception ex) when (
                ex is HttpRequestException or
                    System.Text.Json.JsonException ||
                (ex is OperationCanceledException &&
                 !ct.IsCancellationRequested))
            {
                logger.LogWarning(
                    "Palette retrieval failed: {Error}",
                    ex.GetType().Name);

                expiresAt = clock.GetUtcNow().AddSeconds(10);
            }

            return palette;
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<ApiStatus> SaveAsync(
        string accessToken,
        WebsitePalette updated,
        CancellationToken ct)
    {
        if (!updated.IsValid())
            return ApiStatus.Invalid;

        await gate.WaitAsync(ct);

        try
        {
            using var http = clients.CreateClient("WebsitePalette");

            using var request = new HttpRequestMessage(
                HttpMethod.Put,
                "api/admin/website/palette");

            request.Headers.Authorization =
                new AuthenticationHeaderValue(
                    "Bearer", accessToken);

            request.Content = JsonContent.Create(updated);

            using var response = await http.SendAsync(request, ct);

            if (response.IsSuccessStatusCode)
            {
                palette = updated;
                expiresAt = clock.GetUtcNow().AddSeconds(60);

                return ApiStatus.Ok;
            }

            if (response.StatusCode is
                HttpStatusCode.Unauthorized or
                HttpStatusCode.Forbidden)
                return ApiStatus.Denied;

            if (response.StatusCode == HttpStatusCode.BadRequest)
                return ApiStatus.Invalid;

            return ApiStatus.Unavailable;
        }
        catch (Exception ex) when (
            ex is HttpRequestException ||
            (ex is OperationCanceledException &&
             !ct.IsCancellationRequested))
        {
            logger.LogWarning(
                "Palette update failed: {Error}",
                ex.GetType().Name);

            expiresAt = DateTimeOffset.MinValue;

            return ApiStatus.Unavailable;
        }
        finally
        {
            gate.Release();
        }
    }
}
