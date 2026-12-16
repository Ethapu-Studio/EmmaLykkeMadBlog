using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Services.Interfaces;

public interface IRecipeService
{
    Task<RecipeHomeResponse> GetHomeAsync(CancellationToken ct);
    Task<RecipeTaxonomyResponse> GetTaxonomyAsync(CancellationToken ct);
    Task<RecipeDetailResponse?> GetDetailAsync(string slug, CancellationToken ct);
        Task<RecipeListResponse> GetListAsync(RecipeListRequest request, CancellationToken ct);
    Task<RecipeListResponse> GetFavoritesListAsync(Guid userId, RecipeListRequest request, CancellationToken ct);
}
