using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Services.Interfaces;

// Admin calls to the API. The access token is passed in per call and only ever used on the server.
public interface IAdminRecipeApiClient
{
    Task<ApiResponse<IReadOnlyList<AdminCategoryResponse>>> GetCategoriesAsync(
        string accessToken, CancellationToken ct);

    Task<ApiResponse<AdminRecipeSaveResponse>> CreateRecipeAsync(
        string accessToken, AdminRecipeSaveRequest request, CancellationToken ct);

    Task<ApiResponse<AdminRecipeEditResponse>> GetRecipeAsync(
        string accessToken, string slug, CancellationToken ct);

    Task<ApiResponse<AdminRecipeSaveResponse>> UpdateRecipeAsync(
        string accessToken, string slug, AdminRecipeSaveRequest request, CancellationToken ct);

    Task<ApiStatus> DeleteRecipeAsync(string accessToken, string slug, CancellationToken ct);
    
    // The picture is sent as raw bytes. The API checks, re-encodes and stores it.
    Task<ApiResponse<AdminRecipeImageResponse>> UploadImageAsync(
        string accessToken, string slug, Stream image, CancellationToken ct);

    Task<ApiStatus> DeleteImageAsync(string accessToken, string slug, CancellationToken ct);

    Task<ApiResponse<RecipeGalleryResponse>> AppendImageAsync(
        string accessToken, string slug, string alt,
        string version, Stream image, CancellationToken ct);

    Task<ApiResponse<RecipeGalleryResponse>> UpdateGalleryAsync(
        string accessToken, string slug,
        RecipeGalleryUpdateRequest request, CancellationToken ct);
}