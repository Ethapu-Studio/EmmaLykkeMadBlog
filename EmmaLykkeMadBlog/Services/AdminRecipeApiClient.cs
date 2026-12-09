using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;
using System.Net.Http.Headers;

namespace EmmaLykkeMadBlog.Services;

public class AdminRecipeApiClient(HttpClient http, ILogger<AdminRecipeApiClient> logger)
    : ApiClientBase(http, logger), IAdminRecipeApiClient
{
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

        public Task<ApiResponse<AdminRecipeImageResponse>> UploadImageAsync(
        string accessToken, string slug, Stream image, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(slug))
            return Task.FromResult(new ApiResponse<AdminRecipeImageResponse>(ApiStatus.NotFound));

        var content = new StreamContent(image);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");

        return SendAsync<AdminRecipeImageResponse>(
            HttpMethod.Put, "admin.recipes.image.set", RecipeUrl(slug) + "/image", accessToken, null, ct, content);
    }

    public Task<ApiStatus> DeleteImageAsync(string accessToken, string slug, CancellationToken ct) =>
        string.IsNullOrWhiteSpace(slug)
            ? Task.FromResult(ApiStatus.NotFound)
            : SendForStatusAsync(
                HttpMethod.Delete, "admin.recipes.image.delete", RecipeUrl(slug) + "/image", accessToken, ct);
                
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

    public Task<ApiResponse<RecipeGalleryResponse>> UpdateGalleryAsync(
        string accessToken, string slug,
        RecipeGalleryUpdateRequest request, CancellationToken ct) =>
        SendAsync<RecipeGalleryResponse>(
            HttpMethod.Put, "admin.recipes.images.update",
            RecipeUrl(slug) + "/images", accessToken, request, ct);

    // The slug comes from the address bar, so it is escaped into a relative URL.
    private static string RecipeUrl(string slug) => $"api/admin/recipes/{Uri.EscapeDataString(slug)}";
}