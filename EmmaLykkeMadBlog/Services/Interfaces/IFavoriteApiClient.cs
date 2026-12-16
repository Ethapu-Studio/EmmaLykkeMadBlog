using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Services.Interfaces;

public interface IFavoriteApiClient
{
    // The token is attached to this one request only. Expected failures come back as a status and never throw.
    Task<ApiResponse<FavoriteSlugsResponse>> GetSlugsAsync(string accessToken, CancellationToken ct);

    // The signed-in visitor's own favorites, searched, filtered, sorted and paged like the public list.
    Task<ApiResponse<RecipeListResponse>> GetFavoritesListAsync(
        string accessToken, string? search, string? category, RecipeSort? sort, int page,
        IReadOnlyList<string>? tags, CancellationToken ct);

    // Both are safe to repeat. NotFound means the recipe does not exist or is not published.
    Task<ApiStatus> AddAsync(string accessToken, string slug, CancellationToken ct);

    Task<ApiStatus> RemoveAsync(string accessToken, string slug, CancellationToken ct);
}
