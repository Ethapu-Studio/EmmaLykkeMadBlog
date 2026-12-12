using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Services;

public sealed class AdminTaxonomyApiClient(
    HttpClient http,
    ILogger<AdminTaxonomyApiClient> logger)
    : IAdminTaxonomyApiClient
{
    private const string Root = "api/admin/taxonomy";

    private sealed record ErrorResponse(string? Code);

    public Task<TaxonomyApiResult> GetAsync(
        string token, CancellationToken ct) =>
        SendAsync(HttpMethod.Get, Root, token, null, ct);

    public Task<TaxonomyApiResult> CreateCategoryAsync(
        string token, string name, CancellationToken ct) =>
        SendAsync(
            HttpMethod.Post,
            Root + "/categories",
            token,
            new AdminTaxonomyNameRequest(name),
            ct);

    public Task<TaxonomyApiResult> RenameCategoryAsync(
        string token, int id, string name, CancellationToken ct) =>
        SendAsync(
            HttpMethod.Put,
            Root + $"/categories/{id}",
            token,
            new AdminTaxonomyNameRequest(name),
            ct);

    public Task<TaxonomyApiResult> DeleteCategoryAsync(
        string token, int id, CancellationToken ct) =>
        SendAsync(
            HttpMethod.Delete,
            Root + $"/categories/{id}",
            token, null, ct);

    public Task<TaxonomyApiResult> ReorderCategoriesAsync(
        string token,
        AdminCategoryOrderRequest request,
        CancellationToken ct) =>
        SendAsync(
            HttpMethod.Put,
            Root + "/categories/order",
            token, request, ct);

    public Task<TaxonomyApiResult> CreateTagAsync(
        string token, string name, CancellationToken ct) =>
        SendAsync(
            HttpMethod.Post,
            Root + "/tags",
            token,
            new AdminTaxonomyNameRequest(name),
            ct);

    public Task<TaxonomyApiResult> RenameTagAsync(
        string token, int id, string name, CancellationToken ct) =>
        SendAsync(
            HttpMethod.Put,
            Root + $"/tags/{id}",
            token,
            new AdminTaxonomyNameRequest(name),
            ct);

    public Task<TaxonomyApiResult> DeleteTagAsync(
        string token, int id, bool confirmed, CancellationToken ct) =>
        SendAsync(
            HttpMethod.Delete,
            Root + $"/tags/{id}" +
            "?confirmRemoveAssociations=" +
            (confirmed ? "true" : "false"),
            token, null, ct);

    private async Task<TaxonomyApiResult> SendAsync(
        HttpMethod method,
        string url,
        string token,
        object? body,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(token))
            return new(401, "unauthorized");

        try
        {
            using var request =
                new HttpRequestMessage(method, url);

            request.Headers.Authorization =
                new AuthenticationHeaderValue(
                    "Bearer", token);

            request.Headers.Accept.Add(
                new MediaTypeWithQualityHeaderValue(
                    "application/json"));

            if (body is not null)
                request.Content = JsonContent.Create(body);

            using var response =
                await http.SendAsync(request, ct);

            if (method == HttpMethod.Get &&
                response.StatusCode == HttpStatusCode.OK)
            {
                var value = await response.Content
                    .ReadFromJsonAsync<AdminTaxonomyResponse>(ct);

                if (value?.Categories is null ||
                    value.Tags is null)
                {
                    return new(503, "unavailable");
                }

                return new(200, "ok", value);
            }

            if (method != HttpMethod.Get &&
                response.StatusCode == HttpStatusCode.NoContent)
            {
                return new(204, "ok");
            }

            var status = (int)response.StatusCode;

            if (status == 401)
                return new(401, "unauthorized");

            if (status == 403)
                return new(403, "denied");

            if (status == 429)
                return new(429, "rate_limited");

            if (status is 400 or 404 or 409)
            {
                var code = await ReadErrorCodeAsync(
                    response, ct);

                return new(
                    status,
                    code ?? (status switch
                    {
                        400 => "invalid",
                        404 => "not_found",
                        _ => "conflict"
                    }));
            }

            logger.LogWarning(
                "Taxonomy API returned status {Status}",
                status);

            return new(503, "unavailable");
        }
        catch (Exception ex) when (
            ex is HttpRequestException or
                IOException or
                JsonException or
                NotSupportedException ||
            (ex is OperationCanceledException &&
             !ct.IsCancellationRequested))
        {
            logger.LogWarning(
                "Taxonomy API request failed: {Error}",
                ex.GetType().Name);

            return new(503, "unavailable");
        }
    }

    private static async Task<string?> ReadErrorCodeAsync(
        HttpResponseMessage response,
        CancellationToken ct)
    {
        try
        {
            var error = await response.Content
                .ReadFromJsonAsync<ErrorResponse>(ct);

            // Never forward arbitrary backend error messages.
            return error?.Code switch
            {
                "invalid_name" => "invalid_name",
                "invalid_order" => "invalid_order",
                "duplicate_name" => "duplicate_name",
                "category_in_use" => "category_in_use",
                "tag_in_use" => "tag_in_use",
                "order_changed" => "order_changed",
                "not_found" => "not_found",
                "conflict" => "conflict",
                _ => null
            };
        }
        catch (JsonException)
        {
            return null;
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }
}
