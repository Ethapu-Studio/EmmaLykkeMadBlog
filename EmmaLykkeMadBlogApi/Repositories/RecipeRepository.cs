using EmmaLykkeMadBlog.Infrastructure;
using EmmaLykkeMadBlog.Infrastructure.Models;
using EmmaLykkeMadBlog.Repositories.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;
using Microsoft.EntityFrameworkCore;

namespace EmmaLykkeMadBlog.Repositories;

// Read-only queries. Only published recipes are ever returned.
public class RecipeRepository(
    EmmaLykkeMadDbContext db,
    IBlogRepository blog) : IRecipeRepository
{
    public async Task<IReadOnlyList<RecipeCardResponse>> GetLatestAsync(int count, CancellationToken ct) =>
        await db.Recipe
            .AsNoTracking()
            .Where(r => r.IsPublished)
            .OrderByDescending(r => r.PublishedAt)
            .Take(count)
            .Select(r => new RecipeCardResponse(
                r.Slug, r.Title, r.ShortDescription,
                r.Category.Name, r.Category.Slug,
                r.PrepTimeMinutes + r.CookTimeMinutes,
                r.ImagePath, r.ImageAlt)
            {
                Tags = r.RecipeTags
                    .OrderBy(rt => rt.Tag.Name)
                    .ThenBy(rt => rt.Tag.Id)
                    .Select(rt => new RecipeTagResponse(
                        rt.Tag.Name,
                        rt.Tag.Slug))
                    .ToList()
            })
            .ToListAsync(ct);

    // The ready-made list the ranking job writes (see popular_recipe).
    public async Task<IReadOnlyList<RecipeCardResponse>> GetPopularAsync(int count, CancellationToken ct) =>
        await db.PopularRecipe
            .AsNoTracking()
            .Where(p => p.Recipe.IsPublished)
            .OrderBy(p => p.Rank)
            .Take(count)
            .Select(p => new RecipeCardResponse(
                p.Recipe.Slug, p.Recipe.Title, p.Recipe.ShortDescription,
                p.Recipe.Category.Name, p.Recipe.Category.Slug,
                p.Recipe.PrepTimeMinutes + p.Recipe.CookTimeMinutes,
                p.Recipe.ImagePath, p.Recipe.ImageAlt)
            {
                Tags = p.Recipe.RecipeTags
                    .OrderBy(rt => rt.Tag.Name)
                    .ThenBy(rt => rt.Tag.Id)
                    .Select(rt => new RecipeTagResponse(
                        rt.Tag.Name,
                        rt.Tag.Slug))
                    .ToList()
            })
            .ToListAsync(ct);

    public async Task<IReadOnlyList<RecipeCategoryResponse>>
        GetCategoriesWithCountsAsync(CancellationToken ct)
    {
        var categories = await db.Category
            .AsNoTracking()
            .Where(c => c.Recipes.Any(r => r.IsPublished))
            .OrderBy(c => c.SortOrder)
            .ThenBy(c => c.Name)
            .ThenBy(c => c.Id)
            .Select(c => new RecipeCategoryResponse(
                c.Name,
                c.Slug,
                c.Recipes.Count(r => r.IsPublished)))
            .ToListAsync(ct);

        var favoriteCount = await db.Recipe
            .AsNoTracking()
            .CountAsync(r => r.IsPublished && r.IsFavorite, ct);

        // Always first, including when there are no favorites.
        categories.Insert(0, new RecipeCategoryResponse(
            RecipeCategories.FavoritesName,
            RecipeCategories.FavoritesSlug,
            favoriteCount));

        return categories;
    }
    
    
    public async Task<IReadOnlyList<PublicRecipeTagResponse>>
        GetPublicTagsAsync(CancellationToken ct) =>
        await db.Tag
            .AsNoTracking()
            .Where(t => t.RecipeTags.Any(rt => rt.Recipe.IsPublished))
            .OrderBy(t => t.Name)
            .ThenBy(t => t.Id)
            .Select(t => new PublicRecipeTagResponse(
                t.Name,
                t.Slug,
                t.RecipeTags.Count(rt => rt.Recipe.IsPublished)))
            .ToListAsync(ct);

    // One call. Split query so ingredients, steps and tags do not multiply each other's rows.
    public async Task<IReadOnlyList<RecipeReferenceResponse>?>
        GetPublishedReferencesAsync(
            string slug,
            CancellationToken ct)
    {
        // Check the source recipe's current publication status.
        // Never attach reference information to a deleted or
        // unpublished source recipe.
        var source = await db.Recipe
            .AsNoTracking()
            .Where(recipe =>
                recipe.Slug == slug &&
                recipe.IsPublished)
            .Select(recipe => new
            {
                Internal = recipe.References
                    .Where(reference =>
                        reference.ReferencedRecipe.IsPublished)
                    .OrderBy(reference => reference.SortOrder)
                    .ThenBy(reference =>
                        reference.ReferencedRecipeId)
                    .Take(RecipeReferenceRules.MaxReferences)
                    .Select(reference =>
                        new RecipeReferenceResponse(
                            RecipeReferenceKinds.Recipe,
                            reference.ReferencedRecipe.Title,
                            reference.ReferencedRecipe.PrepTimeMinutes +
                                reference.ReferencedRecipe.CookTimeMinutes,
                            reference.ReferencedRecipe.Slug,
                            reference.ReferencedRecipe.ImagePath,
                            null,
                            reference.SortOrder))
                    .ToList(),

                Articles = recipe.ArticleReferences
                    .OrderBy(reference => reference.SortOrder)
                    .ThenBy(reference => reference.ReferencedArticleId)
                    .Take(RecipeReferenceRules.MaxReferences)
                    .Select(reference => new
                    {
                        reference.ReferencedArticleId,
                        reference.SortOrder
                    })
                    .ToList(),

                External = recipe.ExternalReferences
                    .OrderBy(reference => reference.SortOrder)
                    .ThenBy(reference => reference.Id)
                    .Take(RecipeReferenceRules.MaxReferences)
                    .Select(reference =>
                        new RecipeReferenceResponse(
                            RecipeReferenceKinds.External,
                            reference.Title,
                            reference.DurationMinutes,
                            null,
                            null,
                            reference.Url,
                            reference.SortOrder))
                    .ToList()
            })
            .AsSingleQuery()
            .FirstOrDefaultAsync(ct);

        if (source is null)
            return null;

        var articleReferences =
            new List<RecipeReferenceResponse>();

        if (source.Articles.Count > 0)
        {
            var articleIds = source.Articles
                .Select(reference => reference.ReferencedArticleId)
                .Distinct()
                .ToArray();

            var publishedArticles =
                await blog.GetPublicArticleReferencesAsync(
                    articleIds,
                    ct);

            foreach (var association in source.Articles)
            {
                if (!publishedArticles.TryGetValue(
                        association.ReferencedArticleId,
                        out var article))
                {
                    continue;
                }

                if (article.Kind != RecipeReferenceKinds.Article)
                    continue;

                articleReferences.Add(article with
                {
                    SortOrder = association.SortOrder
                });
            }
        }

        return source.Internal
            .Concat(source.External)
            .Concat(articleReferences)
            .OrderBy(reference => reference.SortOrder)
            .ThenBy(reference => reference.Kind)
            .Take(RecipeReferenceRules.MaxReferences)
            .ToList();
    }

    public async Task<Recipe?> GetPublishedBySlugAsync(string slug, CancellationToken ct) =>
        await db.Recipe
            .AsNoTracking()
            .AsSplitQuery()
            .Include(r => r.Category)
            .Include(r => r.Images)
            .Include(r => r.Ingredients)
            .Include(r => r.Steps)
            .Include(r => r.Tips)
            .Include(r => r.RecipeTags).ThenInclude(rt => rt.Tag)
            .FirstOrDefaultAsync(r => r.Slug == slug && r.IsPublished, ct);
    
    
    public async Task<int?> GetPublishedIdBySlugAsync(string slug, CancellationToken ct) =>
        await db.Recipe
            .AsNoTracking()
            .Where(r => r.Slug == slug && r.IsPublished)
            .Select(r => (int?)r.Id)
            .FirstOrDefaultAsync(ct);
    
    public async Task<int> CountPublishedAsync(string? search, string? categorySlug, IReadOnlyList<string> tagSlugs, Guid? favoritesOfUserId, CancellationToken ct) =>
        await Filter(search, categorySlug, tagSlugs, favoritesOfUserId).CountAsync(ct);

    public async Task<IReadOnlyList<RecipeCardResponse>> GetPublishedPageAsync(
        RecipeSort sort, string? search, string? categorySlug, IReadOnlyList<string> tagSlugs, DateOnly popularSince, int skip, int take, Guid? favoritesOfUserId, CancellationToken ct) =>
        await Order(Filter(search, categorySlug, tagSlugs, favoritesOfUserId), sort, search, popularSince)
            .Skip(skip)
            .Take(take)
            .Select(r => new RecipeCardResponse(
                r.Slug, r.Title, r.ShortDescription,
                r.Category.Name, r.Category.Slug,
                r.PrepTimeMinutes + r.CookTimeMinutes,
                r.ImagePath, r.ImageAlt)
            {
                Tags = r.RecipeTags
                    .OrderBy(rt => rt.Tag.Name)
                    .ThenBy(rt => rt.Tag.Id)
                    .Select(rt => new RecipeTagResponse(
                        rt.Tag.Name,
                        rt.Tag.Slug))
                    .ToList()
            })
            .ToListAsync(ct);

    private IQueryable<Recipe> Filter(
        string? search,
        string? categorySlug,
        IReadOnlyList<string> tagSlugs,
        Guid? favoritesOfUserId)
    {
        var query = db.Recipe.AsNoTracking().Where(r => r.IsPublished);

        // Only the signed-in user's own favorites. Everything below then narrows within them.
        if (favoritesOfUserId is { } userId)
        {
            query = query.Where(r => db.RecipeFavorite.Any(f => f.UserId == userId && f.RecipeId == r.Id));
        }

        if (categorySlug == RecipeCategories.FavoritesSlug)
        {
            // Favorites are an additional implicit category.
            // The recipe retains its ordinary CategoryId.
            query = query.Where(r => r.IsFavorite);
        }
        else if (!string.IsNullOrWhiteSpace(categorySlug))
        {
            query = query.Where(r => r.Category.Slug == categorySlug);
        }

        // Every selected tag must be present.
        // Additional tags on the recipe are allowed.
        foreach (var tagSlug in tagSlugs)
        {
            query = query.Where(r =>
                r.RecipeTags.Any(rt => rt.Tag.Slug == tagSlug));
        }

        // Every search word must match the title, short description,
        // an ingredient name or an assigned tag name.
        foreach (var word in SearchWords(search))
        {
            var pattern = $"%{EscapeLike(word)}%";
            query = query.Where(r =>
                EF.Functions.ILike(r.Title, pattern, "\\") ||
                EF.Functions.ILike(r.ShortDescription, pattern, "\\") ||
                r.Ingredients.Any(i =>
                    EF.Functions.ILike(i.Name, pattern, "\\")) ||
                r.RecipeTags.Any(rt =>
                    EF.Functions.ILike(rt.Tag.Name, pattern, "\\")));
        }

        return query;
    }

    // The last sort key is always the id, so paging gives the same order every time.
    private IQueryable<Recipe> Order(IQueryable<Recipe> query, RecipeSort sort, string? search, DateOnly popularSince)
    {
        switch (sort)
        {
            case RecipeSort.Alphabetical:
                return query.OrderBy(r => r.Title).ThenBy(r => r.Id);

            case RecipeSort.Fastest:
                return query
                    .OrderBy(r => r.PrepTimeMinutes + r.CookTimeMinutes)
                    .ThenByDescending(r => r.PublishedAt)
                    .ThenBy(r => r.Id);

            case RecipeSort.Popular:
                return query
                    .OrderByDescending(r => db.RecipeViewDaily
                        .Where(v => v.RecipeId == r.Id && v.ViewDate >= popularSince)
                        .Sum(v => v.UniqueVisitors))
                    .ThenByDescending(r => r.PublishedAt)
                    .ThenBy(r => r.Id);

            case RecipeSort.Relevance when !string.IsNullOrWhiteSpace(search):
            {
                // Recipes with the whole search text in the title come first.
                var phrase = $"%{EscapeLike(search.Trim())}%";
                return query
                    .OrderByDescending(r => EF.Functions.ILike(r.Title, phrase, "\\"))
                    .ThenByDescending(r => r.PublishedAt)
                    .ThenBy(r => r.Id);
            }

            default:
                return query.OrderByDescending(r => r.PublishedAt).ThenBy(r => r.Id);
        }
    }

    private static string[] SearchWords(string? search) =>
        string.IsNullOrWhiteSpace(search)
            ? Array.Empty<string>()
            : search.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(5).ToArray();

    // % and _ are wildcards in LIKE. In the search text they are plain characters.
    private static string EscapeLike(string value) =>
        value.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
}
