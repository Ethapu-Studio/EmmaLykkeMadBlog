using System.Data;
using EmmaLykkeMadBlog.Infrastructure;
using EmmaLykkeMadBlog.Infrastructure.Models;
using EmmaLykkeMadBlog.Repositories.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;
using Microsoft.EntityFrameworkCore;

namespace EmmaLykkeMadBlog.Repositories;

public sealed class AdminTaxonomyRepository(
    EmmaLykkeMadDbContext db) : IAdminTaxonomyRepository
{
    public async Task<AdminTaxonomyResponse> GetAsync(
        CancellationToken ct)
    {
        var categories = await db.Category
            .AsNoTracking()
            .OrderBy(c => c.SortOrder)
            .ThenBy(c => c.Name)
            .ThenBy(c => c.Id)
            .Select(c => new AdminTaxonomyItem(
                c.Id,
                c.Name,
                c.Slug,
                c.SortOrder,
                c.Recipes.Count,
                c.Recipes.Count(r => r.IsPublished)))
            .ToListAsync(ct);

        var tags = await db.Tag
            .AsNoTracking()
            .OrderBy(t => t.Name)
            .ThenBy(t => t.Id)
            .Select(t => new AdminTaxonomyItem(
                t.Id,
                t.Name,
                t.Slug,
                0,
                t.RecipeTags.Count,
                t.RecipeTags.Count(rt => rt.Recipe.IsPublished)))
            .ToListAsync(ct);

        var favoriteCounts = await db.Recipe
            .AsNoTracking()
            .Where(r => r.IsFavorite)
            .GroupBy(r => 1)
            .Select(group => new
            {
                Total = group.Count(),
                Published = group.Count(r => r.IsPublished)
            })
            .SingleOrDefaultAsync(ct);

        return new AdminTaxonomyResponse(categories, tags)
        {
            AutomaticCategory = new AdminTaxonomyItem(
                0,
                RecipeCategories.FavoritesName,
                RecipeCategories.FavoritesSlug,
                0,
                favoriteCounts?.Total ?? 0,
                favoriteCounts?.Published ?? 0)
        };
    }

    public Task<List<Category>> GetCategoriesAsync(
        CancellationToken ct) =>
        db.Category
            .OrderBy(c => c.SortOrder)
            .ThenBy(c => c.Name)
            .ThenBy(c => c.Id)
            .ToListAsync(ct);

    public Task<List<Tag>> GetTagsAsync(
        CancellationToken ct) =>
        db.Tag
            .OrderBy(t => t.Name)
            .ThenBy(t => t.Id)
            .ToListAsync(ct);

    public Task<List<string>> GetCategoryRecipeSlugsAsync(
        int categoryId, CancellationToken ct) =>
        db.Recipe
            .AsNoTracking()
            .Where(r => r.CategoryId == categoryId)
            .Select(r => r.Slug)
            .ToListAsync(ct);

    public Task<List<string>> GetTagRecipeSlugsAsync(
        int tagId, CancellationToken ct) =>
        db.RecipeTag
            .AsNoTracking()
            .Where(rt => rt.TagId == tagId)
            .Select(rt => rt.Recipe.Slug)
            .ToListAsync(ct);

    public void AddCategory(Category category) =>
        db.Category.Add(category);

    public void AddTag(Tag tag) =>
        db.Tag.Add(tag);

    public void RemoveCategory(Category category) =>
        db.Category.Remove(category);

    public void RemoveTag(Tag tag) =>
        db.Tag.Remove(tag);

    public async Task RemoveTagAssociationsAsync(
        int tagId, CancellationToken ct)
    {
        await db.RecipeTag
            .Where(rt => rt.TagId == tagId)
            .ExecuteDeleteAsync(ct);
    }

    public async Task SaveChangesAsync(CancellationToken ct) =>
        await db.SaveChangesAsync(ct);

    public async Task<T> ExecuteAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        CancellationToken ct)
    {
        var strategy = db.Database.CreateExecutionStrategy();

        return await strategy.ExecuteAsync(async () =>
        {
            // A retry must not reuse previously tracked changes.
            db.ChangeTracker.Clear();

            await using var transaction =
                await db.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable, ct);

            var result = await operation(ct);

            await transaction.CommitAsync(ct);

            return result;
        });
    }
}
