using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Services.Interfaces;

public interface IAdminRecipeService
{
    Task<AdminRecipeSaveResult> CreateAsync(Guid adminId, AdminRecipeSaveRequest request, CancellationToken ct);
    Task<IReadOnlyList<AdminCategoryResponse>> GetCategoriesAsync(CancellationToken ct);

    Task<IReadOnlyList<AdminRecipeReferenceOption>>
        SearchReferenceRecipesAsync(
            string? search,
            string? excludeSlug,
            IReadOnlyCollection<int> selectedIds,
            CancellationToken ct);
    
    Task<AdminRecipeEditResponse?> GetAsync(string slug, CancellationToken ct);

    // Null means the recipe does not exist.
    Task<AdminRecipeSaveResult?> UpdateAsync(Guid adminId, string slug, AdminRecipeSaveRequest request, CancellationToken ct);

    Task<bool> DeleteAsync(Guid adminId, string slug, CancellationToken ct);

    // Deletes only the expected unpublished recipe.
    Task<string> DeleteUnpublishedDraftAsync(
        Guid adminId,
        int recipeId,
        string slug,
        DateTime expectedUpdatedAt,
        CancellationToken ct);
}
