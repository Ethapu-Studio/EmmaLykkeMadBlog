using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Services.Interfaces;

// Admin calls to the API. The access token is passed in per call and only ever used on the server.
public interface IAdminRecipeApiClient
{
    Task<ApiResponse<IReadOnlyList<AdminRecipeReferenceOption>>>
        SearchReferenceRecipesAsync(
            string accessToken,
            string? search,
            string? excludeSlug,
            IReadOnlyCollection<int> selectedIds,
            CancellationToken ct);

    Task<ApiResponse<IReadOnlyList<AdminCategoryResponse>>> GetCategoriesAsync(
        string accessToken, CancellationToken ct);

    Task<ApiResponse<AdminRecipeSaveResponse>> CreateRecipeAsync(
        string accessToken, AdminRecipeSaveRequest request, CancellationToken ct);

    Task<ApiResponse<AdminRecipeEditResponse>> GetRecipeAsync(
        string accessToken, string slug, CancellationToken ct);

    Task<ApiResponse<AdminRecipeSaveResponse>> UpdateRecipeAsync(
        string accessToken, string slug, AdminRecipeSaveRequest request, CancellationToken ct);

    Task<ApiStatus> DeleteRecipeAsync(string accessToken, string slug, CancellationToken ct);
    
    Task<ApiResponse<RecipeGalleryResponse>> AppendImageAsync(
        string accessToken, string slug, string alt,
        string version, Stream image, CancellationToken ct);

    Task<ApiResponse<RecipeGalleryResponse>>
        AppendCroppedImageAsync(
            string accessToken,
            string slug,
            string alt,
            string version,
            Stream image,
            ImageCrop crop,
            CancellationToken ct);

    Task<ApiResponse<RecipeImageSourceResponse>>
        GetImageSourceAsync(
            string accessToken,
            string slug,
            int imageId,
            CancellationToken ct);

    Task<ApiResponse<RecipeGalleryResponse>>
        RecropImageAsync(
            string accessToken,
            string slug,
            int imageId,
            RecipeImageCropRequest request,
            CancellationToken ct);

    Task<ApiResponse<RecipeGalleryResponse>> UpdateGalleryAsync(
        string accessToken, string slug,
        RecipeGalleryUpdateRequest request, CancellationToken ct);
}
