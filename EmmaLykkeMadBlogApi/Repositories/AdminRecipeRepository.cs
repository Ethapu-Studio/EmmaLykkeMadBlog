using EmmaLykkeMadBlog.Infrastructure;
using EmmaLykkeMadBlog.Infrastructure.Models;
using EmmaLykkeMadBlog.Repositories.Interfaces;
using Microsoft.EntityFrameworkCore;
using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Repositories;

// Data access for the admin's recipe tools. One database call per method.
public class AdminRecipeRepository(EmmaLykkeMadDbContext db) : IAdminRecipeRepository
{
    public async Task<int?> GetCategoryIdBySlugAsync(string slug, CancellationToken ct) =>
        await db.Category
            .AsNoTracking()
            .Where(c => c.Slug == slug &&
                        c.Slug != RecipeCategories.FavoritesSlug)
            .Select(c => (int?)c.Id)
            .FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<int>> GetExistingTagIdsAsync(
        IReadOnlyCollection<int> tagIds,
        CancellationToken ct)
    {
        if (tagIds.Count == 0)
            return Array.Empty<int>();

        var ids = tagIds.ToArray();

        return await db.Tag
            .AsNoTracking()
            .Where(t => ids.Contains(t.Id))
            .Select(t => t.Id)
            .ToListAsync(ct);
    }

    public async Task<string?> GetImagePathAsync(string slug, CancellationToken ct) =>
        await db.Recipe
            .AsNoTracking()
            .Where(r => r.Slug == slug)
            .Select(r => r.ImagePath)
            .FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<string>> GetSlugsStartingWithAsync(string prefix, CancellationToken ct) =>
        await db.Recipe
            .AsNoTracking()
            .Where(r => r.Slug.StartsWith(prefix))
            .Select(r => r.Slug)
            .ToListAsync(ct);

    
    public async Task<IReadOnlyList<AdminCategoryResponse>> GetCategoriesAsync(CancellationToken ct) =>
        await db.Category
            .AsNoTracking()
            .OrderBy(c => c.SortOrder)
            .ThenBy(c => c.Name)
            .ThenBy(c => c.Id)
            .Select(c => new AdminCategoryResponse(c.Name, c.Slug))
            .ToListAsync(ct);

    public void Add(Recipe recipe) => db.Recipe.Add(recipe);

    public async Task SaveChangesAsync(CancellationToken ct) => await db.SaveChangesAsync(ct);
    
    public async Task<Recipe?> GetBySlugAsync(string slug, CancellationToken ct) =>
        await db.Recipe
            .AsNoTracking()
            .AsSplitQuery()
            .Include(r => r.Category)
            .Include(r => r.Images)
            .Include(r => r.Ingredients)
            .Include(r => r.Steps)
            .Include(r => r.RecipeTags)
            .FirstOrDefaultAsync(r => r.Slug == slug, ct);

    // Tracked, so changes (and removed ingredients and steps) are saved by SaveChangesAsync.
    public async Task<Recipe?> GetBySlugForUpdateAsync(string slug, CancellationToken ct) =>
        await db.Recipe
            .AsSplitQuery()
            .Include(r => r.Images)
            .Include(r => r.Ingredients)
            .Include(r => r.Steps)
            .Include(r => r.RecipeTags)
            .FirstOrDefaultAsync(r => r.Slug == slug, ct);

    public async Task<int> DeleteBySlugAsync(string slug, CancellationToken ct)
    {
        var recipe = db.Recipe.Local.FirstOrDefault(r => r.Slug == slug)
            ?? await db.Recipe.FirstOrDefaultAsync(r => r.Slug == slug, ct);

        if (recipe is null) return 0;

        db.Recipe.Remove(recipe);
        await db.SaveChangesAsync(ct);
        return 1;
    }
}