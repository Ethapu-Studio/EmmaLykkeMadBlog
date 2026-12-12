using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EmmaLykkeMadBlog.DTOs;
using System.Net.Http.Headers;

namespace EmmaLykkeMadBlog.Services;

// Shared handling for every API client: status mapping, error handling and logging in one place.
// Expected failures (timeout, network, 5xx, bad JSON) become Unavailable and never throw into a page.
// A cancelled request (the visitor left) is not an error and is passed on.
// Logs hold the operation name and a status code or error type only: never bodies, headers or tokens.
public abstract class ApiClientBase(HttpClient http, ILogger logger)
{
    protected HttpClient Client => http;

    protected async Task<ApiResponse<T>> GetAsync<T>(string operation, string relativeUrl, CancellationToken ct)
        where T : class
    {
        try
        {
            using var response = await http.GetAsync(relativeUrl, ct);

            if (response.StatusCode == HttpStatusCode.NotFound)
                return new ApiResponse<T>(ApiStatus.NotFound);

            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("API call {Operation} returned status {Status}", operation, (int)response.StatusCode);
                return new ApiResponse<T>(ApiStatus.Unavailable);
            }

            var value = await response.Content.ReadFromJsonAsync<T>(ct);
            if (value is null)
            {
                logger.LogWarning("API call {Operation} returned an empty body", operation);
                return new ApiResponse<T>(ApiStatus.Unavailable);
            }

            return new ApiResponse<T>(ApiStatus.Ok, value);
        }
        catch (Exception ex) when (
            ex is HttpRequestException or JsonException or NotSupportedException ||
            (ex is OperationCanceledException && !ct.IsCancellationRequested)) // timeout, not a leaving visitor
        {
            logger.LogWarning("API call {Operation} failed: {Error}", operation, ex.GetType().Name);
            return new ApiResponse<T>(ApiStatus.Unavailable);
        }
    }

    
    // For calls that only need an outcome: Ok (any 2xx), NotFound or Unavailable. Same error handling as GetAsync.
    protected async Task<ApiStatus> PostAsync<TBody>(
        string operation, string relativeUrl, TBody body, CancellationToken ct)
    {
        try
        {
            using var response = await http.PostAsJsonAsync(relativeUrl, body, ct);

            if (response.IsSuccessStatusCode) return ApiStatus.Ok;
            if (response.StatusCode == HttpStatusCode.NotFound) return ApiStatus.NotFound;

            logger.LogWarning("API call {Operation} returned status {Status}", operation, (int)response.StatusCode);
            return ApiStatus.Unavailable;
        }
        catch (Exception ex) when (
            ex is HttpRequestException ||
            (ex is OperationCanceledException && !ct.IsCancellationRequested))
        {
            logger.LogWarning("API call {Operation} failed: {Error}", operation, ex.GetType().Name);
            return ApiStatus.Unavailable;
        }
    }
    
    // For admin calls. The token is attached to this one request only, never to the shared client.
    // 400 becomes Invalid with the API's error codes, 401 and 403 become Denied.
    protected async Task<ApiResponse<TResult>> SendAsync<TResult>(
        HttpMethod method, string operation, string relativeUrl, string accessToken, object? body, CancellationToken ct,
        HttpContent? rawContent = null,
        bool useStructuredErrors = false,
        bool allowEmptySuccess = false)
        where TResult : class
    {
        try
        {
            using var request = new HttpRequestMessage(method, relativeUrl);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            if (rawContent is not null) request.Content = rawContent; // sent as it is (a picture)
            else if (body is not null) request.Content = JsonContent.Create(body);

            using var response = await http.SendAsync(request, ct);

            switch (response.StatusCode)
            {
                case HttpStatusCode.NotFound:
                    return new ApiResponse<TResult>(ApiStatus.NotFound);
                case HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden:
                    return new ApiResponse<TResult>(ApiStatus.Denied);
                case HttpStatusCode.Conflict:
                    if (useStructuredErrors)
                    {
                        return new ApiResponse<TResult>(
                            ApiStatus.Invalid,
                            null,
                            await ReadStructuredErrorsAsync(
                                response, ct, "conflict"));
                    }

                    return new ApiResponse<TResult>(
                        ApiStatus.Invalid,
                        null,
                        new Dictionary<string, string[]>
                        {
                            ["Image"] = ["gallery_changed"]
                        });

                case HttpStatusCode.BadRequest:
                    return new ApiResponse<TResult>(
                        ApiStatus.Invalid,
                        null,
                        useStructuredErrors
                            ? await ReadStructuredErrorsAsync(
                                response, ct, "invalid")
                            : await ReadErrorsAsync(response, ct));
            }

            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("API call {Operation} returned status {Status}", operation, (int)response.StatusCode);
                return new ApiResponse<TResult>(ApiStatus.Unavailable);
            }

            if (allowEmptySuccess &&
                response.StatusCode == HttpStatusCode.NoContent)
            {
                return new ApiResponse<TResult>(ApiStatus.Ok);
            }

            var value = await response.Content.ReadFromJsonAsync<TResult>(ct);
            return value is null
                ? new ApiResponse<TResult>(ApiStatus.Unavailable)
                : new ApiResponse<TResult>(ApiStatus.Ok, value);
        }
        catch (Exception ex) when (
            ex is HttpRequestException or JsonException or NotSupportedException ||
            (ex is OperationCanceledException && !ct.IsCancellationRequested))
        {
            logger.LogWarning("API call {Operation} failed: {Error}", operation, ex.GetType().Name);
            return new ApiResponse<TResult>(ApiStatus.Unavailable);
        }
    }

    // For calls with no answer body, like DELETE. Same token handling and error handling as SendAsync.
    protected async Task<ApiStatus> SendForStatusAsync(
        HttpMethod method, string operation, string relativeUrl, string accessToken, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(method, relativeUrl);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

            using var response = await http.SendAsync(request, ct);

            if (response.IsSuccessStatusCode) return ApiStatus.Ok;
            if (response.StatusCode == HttpStatusCode.NotFound) return ApiStatus.NotFound;
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden) return ApiStatus.Denied;

            logger.LogWarning("API call {Operation} returned status {Status}", operation, (int)response.StatusCode);
            return ApiStatus.Unavailable;
        }
        catch (Exception ex) when (
            ex is HttpRequestException ||
            (ex is OperationCanceledException && !ct.IsCancellationRequested))
        {
            logger.LogWarning("API call {Operation} failed: {Error}", operation, ex.GetType().Name);
            return ApiStatus.Unavailable;
        }
    }

    // Used by new clients that need the API's actual error code.
    // Existing callers retain their original error handling.
    private static async Task<
        IReadOnlyDictionary<string, string[]>>
        ReadStructuredErrorsAsync(
            HttpResponseMessage response,
            CancellationToken ct,
            string fallback)
    {
        try
        {
            using var document =
                await response.Content
                    .ReadFromJsonAsync<JsonDocument>(ct);

            if (document is not null &&
                document.RootElement.ValueKind ==
                    JsonValueKind.Object)
            {
                var root = document.RootElement;

                if (root.TryGetProperty(
                        "errors", out var errors) &&
                    errors.ValueKind == JsonValueKind.Object)
                {
                    var fields =
                        new Dictionary<string, string[]>();

                    foreach (var field in
                        errors.EnumerateObject())
                    {
                        if (field.Value.ValueKind !=
                            JsonValueKind.Array)
                        {
                            continue;
                        }

                        var codes = field.Value
                            .EnumerateArray()
                            .Where(v =>
                                v.ValueKind ==
                                    JsonValueKind.String)
                            .Select(v => v.GetString()!)
                            .ToArray();

                        if (codes.Length > 0)
                            fields[field.Name] = codes;
                    }

                    if (fields.Count > 0)
                        return fields;
                }

                if (root.TryGetProperty(
                        "code", out var code) &&
                    code.ValueKind == JsonValueKind.String)
                {
                    var value = code.GetString();

                    if (!string.IsNullOrWhiteSpace(value) &&
                        value.Length <= 100)
                    {
                        return new Dictionary<string, string[]>
                        {
                            ["General"] = [value]
                        };
                    }
                }
            }
        }
        catch (Exception ex) when (
            ex is JsonException or NotSupportedException)
        {
            // Fall back to a safe, predictable error code.
        }

        return new Dictionary<string, string[]>
        {
            ["General"] = [fallback]
        };
    }

    private static async Task<IReadOnlyDictionary<string, string[]>> ReadErrorsAsync(
        HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            var problem = await response.Content.ReadFromJsonAsync<ApiValidationProblem>(ct);
            return problem?.Errors ?? new Dictionary<string, string[]>();
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            return new Dictionary<string, string[]>();
        }
    }
}
