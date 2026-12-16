using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Services;

// Signed-in visitors' favorites. Access tokens remain exclusively on the frontend server.
public sealed class FavoriteApiClient(HttpClient http, ILogger<FavoriteApiClient> logger)
    : ApiClientBase(http, logger), IFavoriteApiClient
{
    public Task<ApiResponse<FavoriteSlugsResponse>> GetSlugsAsync(string accessToken, CancellationToken ct) =>
        SendAsync<FavoriteSlugsResponse>(
            HttpMethod.Get, "favorites.slugs", "api/favorites/slugs", accessToken, null, ct);
    public Task<ApiResponse<RecipeListResponse>> GetFavoritesListAsync(
        string accessToken, string? search, string? category, RecipeSort? sort, int page,
        IReadOnlyList<string>? tags, CancellationToken ct)
    {
        // Every value is escaped into the query string, because search text is free input.
        var query = new List<string> { $"page={page}" };
        if (!string.IsNullOrWhiteSpace(search)) query.Add($"search={Uri.EscapeDataString(search)}");
        if (!string.IsNullOrWhiteSpace(category)) query.Add($"category={Uri.EscapeDataString(category)}");
        if (sort is not null) query.Add($"sort={sort}");

        foreach (var tag in tags ?? Array.Empty<string>())
        {
            query.Add($"tag={Uri.EscapeDataString(tag)}");
        }

        return SendAsync<RecipeListResponse>(
            HttpMethod.Get, "favorites.list", $"api/favorites/recipes?{string.Join('&', query)}", accessToken, null, ct);
    }

    public Task<ApiStatus> AddAsync(string accessToken, string slug, CancellationToken ct) =>
        string.IsNullOrWhiteSpace(slug)
            ? Task.FromResult(ApiStatus.NotFound)
            : SendForStatusAsync(HttpMethod.Put, "favorites.add", FavoriteUrl(slug), accessToken, ct);

    public Task<ApiStatus> RemoveAsync(string accessToken, string slug, CancellationToken ct) =>
        string.IsNullOrWhiteSpace(slug)
            ? Task.FromResult(ApiStatus.NotFound)
            : SendForStatusAsync(HttpMethod.Delete, "favorites.remove", FavoriteUrl(slug), accessToken, ct);

    // The slug comes from the address bar, so it is escaped into a relative URL.
    private static string FavoriteUrl(string slug) => $"api/favorites/{Uri.EscapeDataString(slug)}";
}
