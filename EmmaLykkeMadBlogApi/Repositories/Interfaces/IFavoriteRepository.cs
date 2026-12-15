namespace EmmaLykkeMadBlog.Repositories.Interfaces;

public interface IFavoriteRepository
{
    // The user's favorites that are published right now, newest favorite first. One call.
    Task<IReadOnlyList<string>> GetPublishedSlugsAsync(Guid userId, CancellationToken ct);

    // Null when the recipe does not exist or is not published. One call.
    Task<int?> GetPublishedRecipeIdAsync(string slug, CancellationToken ct);

    // True when the recipe is a favorite afterwards (also when it already was).
    // False when the recipe or the user no longer exists. One call.
    Task<bool> AddAsync(Guid userId, int recipeId, CancellationToken ct);

    // Removes the favorite if there is one, found by the recipe's slug. One call.
    Task RemoveAsync(Guid userId, string slug, CancellationToken ct);
}
