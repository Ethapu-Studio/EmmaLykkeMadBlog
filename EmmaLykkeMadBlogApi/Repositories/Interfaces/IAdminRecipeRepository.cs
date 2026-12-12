using EmmaLykkeMadBlog.Infrastructure.Models;
using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Repositories.Interfaces;

public interface IAdminRecipeRepository
{
    Task<int?> GetCategoryIdBySlugAsync(string slug, CancellationToken ct);

    Task<IReadOnlyList<int>> GetExistingTagIdsAsync(
        IReadOnlyCollection<int> tagIds,
        CancellationToken ct);
    Task<IReadOnlyList<AdminRecipeReferenceOption>>
        SearchReferenceRecipesAsync(
            string? search,
            string? excludeSlug,
            IReadOnlyCollection<int> selectedIds,
            CancellationToken ct);

    Task<IReadOnlyList<int>> GetExistingRecipeIdsAsync(
        IReadOnlyCollection<int> recipeIds,
        CancellationToken ct);

    Task<IReadOnlyList<string>> GetSlugsStartingWithAsync(string prefix, CancellationToken ct);
    Task<IReadOnlyList<AdminCategoryResponse>> GetCategoriesAsync(CancellationToken ct);
    // One query each. Drafts are included, because this is the admin's view.
    Task<Recipe?> GetBySlugAsync(string slug, CancellationToken ct);
    Task<Recipe?> GetBySlugForUpdateAsync(string slug, CancellationToken ct);
    // Deletes in one call. The recipe's ingredients, steps, tags and view counts go with it (database cascade).
    Task<int> DeleteBySlugAsync(string slug, CancellationToken ct);
    Task<string?> GetImagePathAsync(string slug, CancellationToken ct);
    void Add(Recipe recipe);
    Task SaveChangesAsync(CancellationToken ct);
}