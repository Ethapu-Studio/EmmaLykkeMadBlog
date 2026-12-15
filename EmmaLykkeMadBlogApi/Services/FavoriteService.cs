using EmmaLykkeMadBlog.Repositories.Interfaces;
using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Services;

public class FavoriteService(IFavoriteRepository favorites) : IFavoriteService
{
    public async Task<FavoriteSlugsResponse> GetSlugsAsync(Guid userId, CancellationToken ct) =>
        new(await favorites.GetPublishedSlugsAsync(userId, ct));

    public async Task<bool> AddAsync(Guid userId, string slug, CancellationToken ct)
    {
        // Drafts and missing recipes are treated alike, so nothing unpublished can be probed.
        var recipeId = await favorites.GetPublishedRecipeIdAsync(slug, ct);
        if (recipeId is null) return false;

        return await favorites.AddAsync(userId, recipeId.Value, ct);
    }

    public Task RemoveAsync(Guid userId, string slug, CancellationToken ct) =>
        favorites.RemoveAsync(userId, slug, ct);
}
