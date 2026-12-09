using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Infrastructure.Models;
using Microsoft.EntityFrameworkCore;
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
    public async Task<RecipeGalleryResult> AppendAsync(
        Guid adminId, string slug, string? alt, string? version,
        Stream body, CancellationToken ct)
    {
        var recipe = await recipes.GetBySlugAsync(slug, ct);
        if (recipe is null) return RecipeGalleryResult.Failed("not_found");

        if (RecipeGalleryResult.Snapshot(recipe).Version != version)
            return RecipeGalleryResult.Failed("gallery_changed");

        if (recipe.Images.Count >= RecipeImageSpec.MaxImages)
            return RecipeGalleryResult.Failed("too_many_images");

        if (!ValidAlt(alt))
            return RecipeGalleryResult.Failed("alt_required");

        var bytes = await ReadLimitedAsync(body, RecipeImageSpec.MaxUploadBytes, ct);
        if (bytes is null) return RecipeGalleryResult.Failed("too_large");

        var processed = await processor.ProcessAsync(bytes, ct);
        if (!processed.Succeeded)
            return RecipeGalleryResult.Failed(processed.ErrorCode!);

        var path = await media.SaveRecipeImageAsync(
            processed.Main!, processed.Thumb!,
            clock.GetUtcNow().UtcDateTime, ct);

        recipe.Images.Add(new RecipeImage
        {
            ImagePath = path,
            ImageAlt = alt!.Trim(),
            SortOrder = recipe.Images.Count
        });

        SyncCover(recipe);

        try
        {
            await recipes.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            media.DeleteRecipeImage(path);
            return RecipeGalleryResult.Failed("gallery_changed");
        }
        catch
        {
            media.DeleteRecipeImage(path);
            throw;
        }

        cache.ForgetRecipe(slug);
        logger.LogInformation("Admin {UserId} added an image to recipe {RecipeId}",
            adminId, recipe.Id);

        return RecipeGalleryResult.Saved(recipe);
    }

    public async Task<RecipeGalleryResult> UpdateAsync(
        Guid adminId, string slug,
        RecipeGalleryUpdateRequest request, CancellationToken ct)
    {
        var recipe = await recipes.GetBySlugAsync(slug, ct);
        if (recipe is null) return RecipeGalleryResult.Failed("not_found");

        if (RecipeGalleryResult.Snapshot(recipe).Version != request.Version)
            return RecipeGalleryResult.Failed("gallery_changed");

        if (request.Images is null ||
            request.Images.Count > RecipeImageSpec.MaxImages)
            return RecipeGalleryResult.Failed("too_many_images");

        var existing = recipe.Images.ToDictionary(i => i.Id);
        var selected = new HashSet<int>();

        foreach (var item in request.Images)
        {
            if (item is null ||
                !existing.ContainsKey(item.Id) ||
                !selected.Add(item.Id))
                return RecipeGalleryResult.Failed("invalid_gallery");

            if (!ValidAlt(item.ImageAlt))
                return RecipeGalleryResult.Failed("alt_required");
        }

        var removed = recipe.Images
            .Where(i => !selected.Contains(i.Id))
            .ToList();

        foreach (var image in removed)
            recipe.Images.Remove(image);

        for (var index = 0; index < request.Images.Count; index++)
        {
            var item = request.Images[index];
            var image = existing[item.Id];

            image.SortOrder = index;
            image.ImageAlt = item.ImageAlt.Trim();
        }

        SyncCover(recipe);

        try
        {
            await recipes.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return RecipeGalleryResult.Failed("gallery_changed");
        }

        foreach (var image in removed)
            media.DeleteRecipeImage(image.ImagePath);

        cache.ForgetRecipe(slug);
        logger.LogInformation("Admin {UserId} updated gallery for recipe {RecipeId}",
            adminId, recipe.Id);

        return RecipeGalleryResult.Saved(recipe);
    }

    private static bool ValidAlt(string? alt) =>
        !string.IsNullOrWhiteSpace(alt) &&
        alt.Trim().Length <= 200 &&
        !alt.Any(char.IsControl);

    private void SyncCover(Recipe recipe)
    {
        var cover = recipe.Images
            .OrderBy(i => i.SortOrder)
            .ThenBy(i => i.Id)
            .FirstOrDefault();

        recipe.ImagePath = cover?.ImagePath;
        recipe.ImageAlt = cover?.ImageAlt;

        var now = clock.GetUtcNow().UtcDateTime;
        var next = recipe.UpdatedAt.AddTicks(10);
        recipe.UpdatedAt = now > next ? now : next;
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