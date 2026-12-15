using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Services.Interfaces;

public interface IFavoriteService
{
    Task<FavoriteSlugsResponse> GetSlugsAsync(Guid userId, CancellationToken ct);

    // True when the recipe is published and is now a favorite (also when it already was).
    // False when the recipe does not exist, is not published, or has just been removed.
    Task<bool> AddAsync(Guid userId, string slug, CancellationToken ct);

    Task RemoveAsync(Guid userId, string slug, CancellationToken ct);
}
