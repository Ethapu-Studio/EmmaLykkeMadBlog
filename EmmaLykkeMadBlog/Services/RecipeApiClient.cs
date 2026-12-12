using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Services;

// Public, read-only recipe data. Talks to the API from the frontend's SERVER; the browser never calls the API.
public class RecipeApiClient(HttpClient http, ILogger<RecipeApiClient> logger)
    : ApiClientBase(http, logger), IRecipeApiClient
{
    public Task<ApiResponse<RecipeTaxonomyResponse>> GetTaxonomyAsync(
        CancellationToken ct) =>
        GetAsync<RecipeTaxonomyResponse>(
            "recipes.taxonomy",
            "api/recipes/browse/taxonomy",
            ct);

    public Task<ApiResponse<RecipeHomeResponse>> GetHomeAsync(CancellationToken ct) =>
        GetAsync<RecipeHomeResponse>("recipes.home", "api/recipes/home", ct);

    public Task<ApiResponse<RecipeDetailResponse>> GetRecipeAsync(string slug, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(slug))
            return Task.FromResult(new ApiResponse<RecipeDetailResponse>(ApiStatus.NotFound));

        // The slug comes from the address bar, so it is escaped into a relative URL, never concatenated raw.
        return GetAsync<RecipeDetailResponse>(
            "recipes.detail", $"api/recipes/{Uri.EscapeDataString(slug)}", ct);
    }
    
    public Task<ApiStatus> TrackViewAsync(string slug, string visitorId, CancellationToken ct) =>
        PostAsync("recipes.view",
            $"api/recipes/{Uri.EscapeDataString(slug)}/view",
            new RecipeViewRequest { VisitorId = visitorId },
            ct);
    
    public Task<ApiResponse<RecipeListResponse>> GetListAsync(
        string? search, string? category, RecipeSort? sort, int page, CancellationToken ct, IReadOnlyList<string>? tags = null)
    {
        // Every value is escaped into the query string, because search text is free input.
        var query = new List<string> { $"page={page}" };
        if (!string.IsNullOrWhiteSpace(search)) query.Add($"search={Uri.EscapeDataString(search)}");
        if (!string.IsNullOrWhiteSpace(category)) query.Add($"category={Uri.EscapeDataString(category)}");
        if (sort is not null) query.Add($"sort={sort}");

        if (tags is not null)
        {
            foreach (var tag in tags)
            {
                query.Add($"tag={Uri.EscapeDataString(tag)}");
            }
        }

        return GetAsync<RecipeListResponse>("recipes.list", $"api/recipes?{string.Join('&', query)}", ct);
    }
}