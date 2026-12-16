using EmmaLykkeMadBlog.Repositories.Interfaces;
using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;
using Microsoft.Extensions.Caching.Memory;
using EmmaLykkeMadBlog.Infrastructure.Models;

namespace EmmaLykkeMadBlog.Services;

public class RecipeService(IRecipeRepository recipes, IMemoryCache cache, TimeProvider clock) : IRecipeService
{
    private const string HomeCacheKey = RecipeCacheKeys.Home;
    private static readonly TimeSpan HomeCacheTime = TimeSpan.FromSeconds(60);
    private const int PopularCount = 3;
    private const int LatestCount = 8;
    private const int ListPageSize = 12;
    private const int PopularWindowDays = 30;
    private static readonly TimeSpan DetailCacheTime = TimeSpan.FromSeconds(60);

    public async Task<RecipeTaxonomyResponse> GetTaxonomyAsync(
        CancellationToken ct)
    {
        // Only public information is returned.
        // No recipe cards, draft counts or administrator data.
        var categories = await recipes.GetCategoriesWithCountsAsync(ct);
        var tags = await recipes.GetPublicTagsAsync(ct);

        return new RecipeTaxonomyResponse(categories, tags);
    }

    public async Task<RecipeHomeResponse> GetHomeAsync(CancellationToken ct)
    {
        if (cache.TryGetValue(HomeCacheKey, out RecipeHomeResponse? cached) && cached is not null)
            return cached;

        var latest = await recipes.GetLatestAsync(LatestCount, ct);
        var popular = (await recipes.GetPopularAsync(PopularCount, ct)).ToList();

        // Until enough recipes have views, the popular box is filled up with the newest recipes.
        foreach (var recipe in latest)
        {
            if (popular.Count >= PopularCount) break;
            if (popular.All(p => p.Slug != recipe.Slug)) popular.Add(recipe);
        }

        var categories = await recipes.GetCategoriesWithCountsAsync(ct);
        var home = new RecipeHomeResponse(popular, latest, categories);

        cache.Set(HomeCacheKey, home, HomeCacheTime);
        return home;
    }
    
    // The slug is validated by the controller before it gets here.
    public async Task<RecipeDetailResponse?> GetDetailAsync(string slug, CancellationToken ct)
    {
        var key = RecipeCacheKeys.Detail(slug);

        if (!cache.TryGetValue(
                key,
                out RecipeDetailResponse? detail) ||
            detail is null)
        {
            var recipe =
                await recipes.GetPublishedBySlugAsync(
                    slug, ct);

            // Missing recipes are never cached.
            if (recipe is null)
                return null;

            detail = ToDetail(recipe);

            // Cache only the main recipe content.
            cache.Set(key, detail, DetailCacheTime);
        }

        // Reference titles, durations, photographs and publication
        // status are read fresh, even on a detail-cache hit.
        var references =
            await recipes.GetPublishedReferencesAsync(
                slug, ct);

        if (references is null)
        {
            cache.Remove(key);
            return null;
        }

        // Return a new record. Never mutate the cached response.
        return detail with
        {
            References = references
        };
    }

    // Lists are not cached: the search text is free input, so a cache would grow without limit.
    public Task<RecipeListResponse> GetListAsync(RecipeListRequest request, CancellationToken ct) =>
        ListAsync(request, null, ct);

    // The signed-in visitor's own favorites, searched, filtered, sorted and paged like the public list.
    public Task<RecipeListResponse> GetFavoritesListAsync(Guid userId, RecipeListRequest request, CancellationToken ct) =>
        ListAsync(request, userId, ct);

    private async Task<RecipeListResponse> ListAsync(RecipeListRequest request, Guid? favoritesOfUserId, CancellationToken ct)
    {
        var search = string.IsNullOrWhiteSpace(request.Search) ? null : request.Search.Trim();
        var category = string.IsNullOrWhiteSpace(request.Category) ? null : request.Category;

        // Duplicate selections have no additional filtering effect.
        var tagSlugs = (request.Tag ?? Array.Empty<string>())
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        // Relevance only makes sense with a search text. Otherwise the newest come first.
        var sort = request.Sort ?? (search is null ? RecipeSort.Newest : RecipeSort.Relevance);
        if (sort == RecipeSort.Relevance && search is null) sort = RecipeSort.Newest;

        var total = await recipes.CountPublishedAsync(search, category, tagSlugs, favoritesOfUserId, ct);
        var totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)ListPageSize));
        var page = Math.Min(request.Page, totalPages);

        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var items = await recipes.GetPublishedPageAsync(
            sort, search, category, tagSlugs, today.AddDays(-(PopularWindowDays - 1)), (page - 1) * ListPageSize, ListPageSize, favoritesOfUserId, ct);

        var categories = await recipes.GetCategoriesWithCountsAsync(ct);

        return new RecipeListResponse(items, total, page, ListPageSize, totalPages, categories);
    }

    private static RecipeDetailResponse ToDetail(Recipe r) => new(
        r.Slug, r.Title, r.ShortDescription, r.Introduction,
        r.Category.Name, r.Category.Slug,
        r.ImagePath, r.ImageAlt,
        r.PrepTimeMinutes, r.CookTimeMinutes, r.PrepTimeMinutes + r.CookTimeMinutes, r.Servings,
        r.PublishedAt,
        r.Ingredients
            .OrderBy(i => i.SortOrder)
            .GroupBy(i => i.GroupName)
            .Select(g => new RecipeIngredientGroupResponse(
                g.Key,
                g.Select(i => new RecipeIngredientResponse(i.Name, i.Amount, i.Unit, i.Note)).ToList()))
            .ToList(),
        r.Steps
            .OrderBy(s => s.StepNumber)
            .Select(s => new RecipeStepResponse(s.StepNumber, s.Instruction))
            .ToList(),
        r.RecipeTags.Select(t => t.Tag.Name).OrderBy(n => n).ToList(),
        new RecipeNutritionResponse(
            r.Calories, r.ProteinG, r.CarbsG, r.FatG, r.FiberG, r.SugarG, r.SaltG, r.SaturatedFatG))
    {
        TagItems = r.RecipeTags
            .OrderBy(rt => rt.Tag.Name)
            .ThenBy(rt => rt.Tag.Id)
            .Select(rt => new RecipeTagResponse(
                rt.Tag.Name,
                rt.Tag.Slug))
            .ToList(),

        Tips = r.Tips
            .OrderBy(t => t.SortOrder)
            .Select(t => t.Text)
            .ToList(),

        Images = r.Images
            .OrderBy(i => i.SortOrder)
            .ThenBy(i => i.Id)
            .Select(i => new RecipeImageResponse(
                i.Id, i.ImagePath, i.ImageAlt, i.SortOrder))
            .ToList()
    };
}
