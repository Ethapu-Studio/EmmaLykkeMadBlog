using EmmaLykkeMadBlog.Infrastructure;
using EmmaLykkeMadBlog.Infrastructure.Models;
using EmmaLykkeMadBlog.Repositories.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace EmmaLykkeMadBlog.Repositories;

public class RecipeImageRepository(EmmaLykkeMadDbContext db) : IRecipeImageRepository
{
    public async Task<Recipe?> GetBySlugAsync(string slug, CancellationToken ct) =>
        await db.Recipe
            .Include(r => r.Images)
            .FirstOrDefaultAsync(r => r.Slug == slug, ct);

    public async Task SaveChangesAsync(CancellationToken ct) => await db.SaveChangesAsync(ct);
}