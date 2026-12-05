using EmmaLykkeMadBlog.DTOs;

namespace EmmaLykkeMadBlog.Services.Interfaces;

public interface IRecipeImageService
{
    // Replaces the recipe's image with the uploaded one. An error code comes back instead if anything is wrong.
    Task<RecipeImageResult> SetAsync(Guid adminId, string slug, Stream body, CancellationToken ct);

    // False means the recipe does not exist. A recipe without an image is simply left as it is.
    Task<bool> RemoveAsync(Guid adminId, string slug, CancellationToken ct);
}