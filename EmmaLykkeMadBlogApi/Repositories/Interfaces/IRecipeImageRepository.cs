using EmmaLykkeMadBlog.Infrastructure.Models;

namespace EmmaLykkeMadBlog.Repositories.Interfaces;

public interface IRecipeImageRepository
{
    // Tracked, so a changed image path is saved by SaveChangesAsync.
    Task<Recipe?> GetBySlugAsync(string slug, CancellationToken ct);

    Task SaveChangesAsync(CancellationToken ct);
}