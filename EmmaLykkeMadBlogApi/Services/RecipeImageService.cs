using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Repositories.Interfaces;
using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;
using Microsoft.Extensions.Caching.Memory;

namespace EmmaLykkeMadBlog.Services;

public class RecipeImageService(
    IRecipeImageRepository recipes,
    IImageProcessor processor,
    IMediaStorage media,
    IMemoryCache cache,
    TimeProvider clock,
    ILogger<RecipeImageService> logger) : IRecipeImageService
{
    public async Task<RecipeImageResult> SetAsync(Guid adminId, string slug, Stream body, CancellationToken ct)
    {
        var recipe = await recipes.GetBySlugAsync(slug, ct);
        if (recipe is null) return RecipeImageResult.Failed("not_found");

        // The description comes first: no image without one.
        if (string.IsNullOrWhiteSpace(recipe.ImageAlt)) return RecipeImageResult.Failed("alt_required");

        var bytes = await ReadLimitedAsync(body, RecipeImageSpec.MaxUploadBytes, ct);
        if (bytes is null) return RecipeImageResult.Failed("too_large");

        var processed = await processor.ProcessAsync(bytes, ct);
        if (!processed.Succeeded) return RecipeImageResult.Failed(processed.ErrorCode!);

        var now = clock.GetUtcNow().UtcDateTime;
        var oldPath = recipe.ImagePath;
        var newPath = await media.SaveRecipeImageAsync(processed.Main!, processed.Thumb!, now, ct);

        recipe.ImagePath = newPath;
        recipe.UpdatedAt = now;

        try
        {
            await recipes.SaveChangesAsync(ct);
        }
        catch
        {
            media.DeleteRecipeImage(newPath); // do not leave an unused file behind
            throw;
        }

        if (oldPath is not null) media.DeleteRecipeImage(oldPath);
        cache.ForgetRecipe(slug);

        logger.LogInformation("Admin {UserId} set the image of recipe {RecipeId}", adminId, recipe.Id);
        return RecipeImageResult.Saved(newPath);
    }

    public async Task<bool> RemoveAsync(Guid adminId, string slug, CancellationToken ct)
    {
        var recipe = await recipes.GetBySlugAsync(slug, ct);
        if (recipe is null) return false;

        var oldPath = recipe.ImagePath;

        recipe.ImagePath = null;
        recipe.ImageAlt = null;
        recipe.UpdatedAt = clock.GetUtcNow().UtcDateTime;
        await recipes.SaveChangesAsync(ct);

        if (oldPath is not null) media.DeleteRecipeImage(oldPath);
        cache.ForgetRecipe(slug);

        logger.LogInformation("Admin {UserId} removed the image of recipe {RecipeId}", adminId, recipe.Id);
        return true;
    }

    // Reads at most the limit. A longer body is refused instead of being kept in memory.
    private static async Task<byte[]?> ReadLimitedAsync(Stream body, int maxBytes, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81_920];
        int read;

        while ((read = await body.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + read > maxBytes) return null;
            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }
}