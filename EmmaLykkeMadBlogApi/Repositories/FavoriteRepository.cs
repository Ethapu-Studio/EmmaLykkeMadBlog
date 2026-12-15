using EmmaLykkeMadBlog.Infrastructure;
using EmmaLykkeMadBlog.Infrastructure.Models;
using EmmaLykkeMadBlog.Repositories.Interfaces;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace EmmaLykkeMadBlog.Repositories;

// A user's favorites. Own queries only, EF Core only, one database call per method.
public class FavoriteRepository(EmmaLykkeMadDbContext db) : IFavoriteRepository
{
    public async Task<IReadOnlyList<string>> GetPublishedSlugsAsync(Guid userId, CancellationToken ct) =>
        await db.RecipeFavorite
            .AsNoTracking()
            .Where(f => f.UserId == userId && f.Recipe.IsPublished)
            .OrderByDescending(f => f.CreatedAt)
            .ThenBy(f => f.RecipeId)
            .Select(f => f.Recipe.Slug)
            .ToListAsync(ct);

    public async Task<int?> GetPublishedRecipeIdAsync(string slug, CancellationToken ct) =>
        await db.Recipe
            .AsNoTracking()
            .Where(r => r.Slug == slug && r.IsPublished)
            .Select(r => (int?)r.Id)
            .FirstOrDefaultAsync(ct);

    public async Task<bool> AddAsync(Guid userId, int recipeId, CancellationToken ct)
    {
        db.RecipeFavorite.Add(new RecipeFavorite { UserId = userId, RecipeId = recipeId });

        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException ex) when (
            ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Already a favorite (for example a double click). That is the wanted end state.
            return true;
        }
        catch (DbUpdateException ex) when (
            ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation })
        {
            // The recipe or the account was deleted a moment ago.
            return false;
        }
    }

    public async Task RemoveAsync(Guid userId, string slug, CancellationToken ct) =>
        await db.RecipeFavorite
            .Where(f => f.UserId == userId &&
                db.Recipe.Any(r => r.Id == f.RecipeId && r.Slug == slug))
            .ExecuteDeleteAsync(ct);
}
