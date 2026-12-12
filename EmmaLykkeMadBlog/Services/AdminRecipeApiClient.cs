using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;
using System.Net.Http.Headers;

namespace EmmaLykkeMadBlog.Services;

public class AdminRecipeApiClient(HttpClient http, ILogger<AdminRecipeApiClient> logger)
    : ApiClientBase(http, logger), IAdminRecipeApiClient
{
    public Task<ApiResponse<IReadOnlyList<AdminRecipeReferenceOption>>>
        SearchReferenceRecipesAsync(
            string accessToken,
            string? search,
            string? excludeSlug,
            IReadOnlyCollection<int> selectedIds,
            CancellationToken ct)
    {
        var parameters = new List<string>();

        if (!string.IsNullOrWhiteSpace(search))
        {
            parameters.Add(
                "search=" +
                Uri.EscapeDataString(search.Trim()));
        }

        if (!string.IsNullOrWhiteSpace(excludeSlug))
        {
            parameters.Add(
                "excludeSlug=" +
                Uri.EscapeDataString(excludeSlug));
        }

        foreach (var id in selectedIds.Distinct())
        {
            parameters.Add(
                "selectedId=" +
                id.ToString(
                    System.Globalization.CultureInfo.InvariantCulture));
        }

        var url = "api/admin/recipes/references/search";

        if (parameters.Count > 0)
            url += "?" + string.Join("&", parameters);

        return SendAsync<
            IReadOnlyList<AdminRecipeReferenceOption>>(
                HttpMethod.Get,
                "admin.recipes.references.search",
                url,
                accessToken,
                null,
                ct);
    }

    public Task<ApiResponse<IReadOnlyList<AdminCategoryResponse>>> GetCategoriesAsync(
        string accessToken, CancellationToken ct) =>
        SendAsync<IReadOnlyList<AdminCategoryResponse>>(
            HttpMethod.Get, "admin.categories", "api/admin/categories", accessToken, null, ct);

    public Task<ApiResponse<AdminRecipeSaveResponse>> CreateRecipeAsync(
        string accessToken, AdminRecipeSaveRequest request, CancellationToken ct) =>
        SendAsync<AdminRecipeSaveResponse>(
            HttpMethod.Post, "admin.recipes.create", "api/admin/recipes", accessToken, request, ct);
    
    public Task<ApiResponse<AdminRecipeEditResponse>> GetRecipeAsync(
        string accessToken, string slug, CancellationToken ct) =>
        string.IsNullOrWhiteSpace(slug)
            ? Task.FromResult(new ApiResponse<AdminRecipeEditResponse>(ApiStatus.NotFound))
            : SendAsync<AdminRecipeEditResponse>(
                HttpMethod.Get, "admin.recipes.get", RecipeUrl(slug), accessToken, null, ct);

    public Task<ApiResponse<AdminRecipeSaveResponse>> UpdateRecipeAsync(
        string accessToken, string slug, AdminRecipeSaveRequest request, CancellationToken ct) =>
        string.IsNullOrWhiteSpace(slug)
            ? Task.FromResult(new ApiResponse<AdminRecipeSaveResponse>(ApiStatus.NotFound))
            : SendAsync<AdminRecipeSaveResponse>(
                HttpMethod.Put, "admin.recipes.update", RecipeUrl(slug), accessToken, request, ct);

    public Task<ApiStatus> DeleteRecipeAsync(string accessToken, string slug, CancellationToken ct) =>
        string.IsNullOrWhiteSpace(slug)
            ? Task.FromResult(ApiStatus.NotFound)
            : SendForStatusAsync(HttpMethod.Delete, "admin.recipes.delete", RecipeUrl(slug), accessToken, ct);

    public Task<ApiResponse<RecipeGalleryResponse>> AppendImageAsync(
        string accessToken, string slug, string alt,
        string version, Stream image, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(slug))
            return Task.FromResult(
                new ApiResponse<RecipeGalleryResponse>(ApiStatus.NotFound));

        var content = new StreamContent(image);
        content.Headers.ContentType =
            new MediaTypeHeaderValue("application/octet-stream");

        var url = RecipeUrl(slug) + "/images" +
            $"?alt={Uri.EscapeDataString(alt)}" +
            $"&version={Uri.EscapeDataString(version)}";

        return SendAsync<RecipeGalleryResponse>(
            HttpMethod.Post, "admin.recipes.images.append",
            url, accessToken, null, ct, content);
    }

    private const int MaxPrivateSourceBytes =
        200 * 1024 * 1024;

    public Task<ApiResponse<RecipeGalleryResponse>>
        AppendCroppedImageAsync(
            string accessToken,
            string slug,
            string alt,
            string version,
            Stream image,
            ImageCrop crop,
            CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(slug))
            return Task.FromResult(
                new ApiResponse<RecipeGalleryResponse>(
                    ApiStatus.NotFound));

        if (crop is null || !crop.IsValid())
            return Task.FromResult(
                new ApiResponse<RecipeGalleryResponse>(
                    ApiStatus.Invalid,
                    null,
                    new Dictionary<string, string[]>
                    {
                        ["Image"] = ["invalid_crop"]
                    }));

        var culture =
            System.Globalization.CultureInfo.InvariantCulture;

        var content = new StreamContent(image);

        content.Headers.ContentType =
            new MediaTypeHeaderValue(
                "application/octet-stream");

        var url = RecipeUrl(slug) +
            "/images/cropped" +
            $"?alt={Uri.EscapeDataString(alt)}" +
            $"&version={Uri.EscapeDataString(version)}" +
            $"&centerX={Uri.EscapeDataString(crop.CenterX.ToString("R", culture))}" +
            $"&centerY={Uri.EscapeDataString(crop.CenterY.ToString("R", culture))}" +
            $"&zoom={Uri.EscapeDataString(crop.Zoom.ToString("R", culture))}";

        return SendAsync<RecipeGalleryResponse>(
            HttpMethod.Post,
            "admin.recipes.images.append_cropped",
            url,
            accessToken,
            null,
            ct,
            content);
    }

    public Task<ApiResponse<RecipeGalleryResponse>>
        RecropImageAsync(
            string accessToken,
            string slug,
            int imageId,
            RecipeImageCropRequest request,
            CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(slug) ||
            imageId <= 0)
        {
            return Task.FromResult(
                new ApiResponse<RecipeGalleryResponse>(
                    ApiStatus.NotFound));
        }

        if (request.Crop is not { } crop ||
            !crop.IsValid())
        {
            return Task.FromResult(
                new ApiResponse<RecipeGalleryResponse>(
                    ApiStatus.Invalid,
                    null,
                    new Dictionary<string, string[]>
                    {
                        ["Image"] = ["invalid_crop"]
                    }));
        }

        var url = RecipeUrl(slug) +
            $"/images/{imageId}/crop";

        return SendAsync<RecipeGalleryResponse>(
            HttpMethod.Put,
            "admin.recipes.images.recrop",
            url,
            accessToken,
            request,
            ct);
    }

    public async Task<ApiResponse<RecipeImageSourceResponse>>
        GetImageSourceAsync(
            string accessToken,
            string slug,
            int imageId,
            CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(slug) ||
            imageId <= 0)
        {
            return new ApiResponse<RecipeImageSourceResponse>(
                ApiStatus.NotFound);
        }

        using var timeout =
            CancellationTokenSource.CreateLinkedTokenSource(ct);

        timeout.CancelAfter(TimeSpan.FromSeconds(60));

        var token = timeout.Token;

        try
        {
            var url = RecipeUrl(slug) +
                $"/images/{imageId}/source";

            using var request = new HttpRequestMessage(
                HttpMethod.Get, url);

            request.Headers.Authorization =
                new AuthenticationHeaderValue(
                    "Bearer", accessToken);

            request.Headers.Accept.Add(
                new MediaTypeWithQualityHeaderValue(
                    "image/webp"));

            using var response = await Client.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                token);

            switch (response.StatusCode)
            {
                case System.Net.HttpStatusCode.NotFound:
                    return new ApiResponse<RecipeImageSourceResponse>(
                        ApiStatus.NotFound);

                case System.Net.HttpStatusCode.Unauthorized:
                case System.Net.HttpStatusCode.Forbidden:
                    return new ApiResponse<RecipeImageSourceResponse>(
                        ApiStatus.Denied);
            }

            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning(
                    "Image source request returned status {Status}",
                    (int)response.StatusCode);

                return new ApiResponse<RecipeImageSourceResponse>(
                    ApiStatus.Unavailable);
            }

            if (!string.Equals(
                response.Content.Headers.ContentType?.MediaType,
                "image/webp",
                StringComparison.OrdinalIgnoreCase))
            {
                return new ApiResponse<RecipeImageSourceResponse>(
                    ApiStatus.Invalid);
            }

            var length =
                response.Content.Headers.ContentLength;

            if (length.HasValue &&
                (length.Value <= 0 ||
                 length.Value > MaxPrivateSourceBytes))
            {
                return new ApiResponse<RecipeImageSourceResponse>(
                    ApiStatus.Invalid);
            }

            if (!TryReadCropHeader(
                    response, "X-Crop-Center-X", out var x) ||
                !TryReadCropHeader(
                    response, "X-Crop-Center-Y", out var y) ||
                !TryReadCropHeader(
                    response, "X-Crop-Zoom", out var zoom))
            {
                return new ApiResponse<RecipeImageSourceResponse>(
                    ApiStatus.Invalid);
            }

            var crop = new ImageCrop(x, y, zoom);

            if (!crop.IsValid())
                return new ApiResponse<RecipeImageSourceResponse>(
                    ApiStatus.Invalid);

            // Stream the binary response rather than
            // increasing the client's normal JSON limit.
            await using var stream =
                await response.Content.ReadAsStreamAsync(token);

            using var buffer = new MemoryStream();

            var chunk = new byte[81920];

            while (true)
            {
                var read = await stream.ReadAsync(
                    chunk.AsMemory(), token);

                if (read == 0) break;

                if (buffer.Length + read >
                    MaxPrivateSourceBytes)
                {
                    return new ApiResponse<RecipeImageSourceResponse>(
                        ApiStatus.Invalid);
                }

                await buffer.WriteAsync(
                    chunk.AsMemory(0, read), token);
            }

            if (buffer.Length == 0)
                return new ApiResponse<RecipeImageSourceResponse>(
                    ApiStatus.Invalid);

            if (length.HasValue &&
                buffer.Length != length.Value)
            {
                return new ApiResponse<RecipeImageSourceResponse>(
                    ApiStatus.Invalid);
            }

            token.ThrowIfCancellationRequested();

            return new ApiResponse<RecipeImageSourceResponse>(
                ApiStatus.Ok,
                new RecipeImageSourceResponse(
                    buffer.ToArray(),
                    crop));
        }
        catch (Exception ex) when (
            ex is HttpRequestException or IOException ||
            (ex is OperationCanceledException &&
             !ct.IsCancellationRequested))
        {
            logger.LogWarning(
                "Image source request failed: {Error}",
                ex.GetType().Name);

            return new ApiResponse<RecipeImageSourceResponse>(
                ApiStatus.Unavailable);
        }
    }

    private static bool TryReadCropHeader(
        HttpResponseMessage response,
        string name,
        out double value)
    {
        value = 0;

        if (!response.Headers.TryGetValues(
            name, out var values))
        {
            return false;
        }

        var entries = values.ToArray();

        return entries.Length == 1 &&
            double.TryParse(
                entries[0],
                System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture,
                out value) &&
            double.IsFinite(value);
    }

    public Task<ApiResponse<RecipeGalleryResponse>> UpdateGalleryAsync(
        string accessToken, string slug,
        RecipeGalleryUpdateRequest request, CancellationToken ct) =>
        SendAsync<RecipeGalleryResponse>(
            HttpMethod.Put, "admin.recipes.images.update",
            RecipeUrl(slug) + "/images", accessToken, request, ct);

    // The slug comes from the address bar, so it is escaped into a relative URL.
    private static string RecipeUrl(string slug) => $"api/admin/recipes/{Uri.EscapeDataString(slug)}";
}
