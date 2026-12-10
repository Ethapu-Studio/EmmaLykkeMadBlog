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
        {
            media.DeleteRecipeImage(image.ImagePath);

            if (image.SourceImageId is { } sourceId &&
                sourceId != Guid.Empty)
            {
                media.DeleteSourceImage(sourceId);
            }
        }

        cache.ForgetRecipe(slug);
        logger.LogInformation("Admin {UserId} updated gallery for recipe {RecipeId}",
            adminId, recipe.Id);

        return RecipeGalleryResult.Saved(recipe);
    }

    public async Task<RecipeGalleryResult> AppendCroppedAsync(
        Guid adminId,
        string slug,
        string? alt,
        string? version,
        Stream body,
        ImageCrop crop,
        CancellationToken ct)
    {
        if (crop is null || !crop.IsValid())
            return RecipeGalleryResult.Failed(
                "invalid_crop");

        var recipe = await recipes.GetBySlugAsync(
            slug, ct);

        if (recipe is null)
            return RecipeGalleryResult.Failed(
                "not_found");

        if (RecipeGalleryResult.Snapshot(recipe).Version
            != version)
        {
            return RecipeGalleryResult.Failed(
                "gallery_changed");
        }

        if (recipe.Images.Count >= RecipeImageSpec.MaxImages)
            return RecipeGalleryResult.Failed(
                "too_many_images");

        if (!ValidAlt(alt))
            return RecipeGalleryResult.Failed(
                "alt_required");

        var bytes = await ReadLimitedAsync(
            body,
            RecipeImageSpec.MaxUploadBytes,
            ct);

        if (bytes is null)
            return RecipeGalleryResult.Failed(
                "too_large");

        var source = await processor.ProcessSourceAsync(
            bytes, ct);

        if (!source.Succeeded)
            return RecipeGalleryResult.Failed(
                source.ErrorCode ?? "invalid_image");

        if (!crop.FitsSource(
            source.Width,
            source.Height,
            RecipeImageSpec.MainWidth,
            RecipeImageSpec.MainHeight))
        {
            return RecipeGalleryResult.Failed(
                "invalid_crop");
        }

        var cropped = await processor.ProcessCropAsync(
            source.Image!,
            crop,
            false,
            ct);

        if (!cropped.Succeeded ||
            cropped.Thumb is null)
        {
            return RecipeGalleryResult.Failed(
                cropped.ErrorCode ?? "invalid_image");
        }

        Guid? sourceId = null;
        string? path = null;

        var databaseWriteStarted = false;

        try
        {
            sourceId = await media.SaveSourceImageAsync(
                source.Image!, ct);

            path = await media.SaveRecipeImageAsync(
                cropped.Main!,
                cropped.Thumb,
                clock.GetUtcNow().UtcDateTime,
                ct);

            recipe.Images.Add(new RecipeImage
            {
                ImagePath = path,
                ImageAlt = alt!.Trim(),
                SortOrder = recipe.Images.Count,

                SourceImageId = sourceId,

                CropCenterX = crop.CenterX,
                CropCenterY = crop.CenterY,
                CropZoom = crop.Zoom
            });

            SyncCover(recipe);

            ct.ThrowIfCancellationRequested();

            databaseWriteStarted = true;

            await recipes.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            if (path is not null)
                media.DeleteRecipeImage(path);

            if (sourceId is { } id)
                media.DeleteSourceImage(id);

            return RecipeGalleryResult.Failed(
                "gallery_changed");
        }
        catch
        {
            // Before the database write, new files are
            // safe to remove. If the commit outcome is
            // uncertain, retain them for reconciliation.
            if (!databaseWriteStarted)
            {
                if (path is not null)
                    media.DeleteRecipeImage(path);

                if (sourceId is { } id)
                    media.DeleteSourceImage(id);
            }
            else
            {
                logger.LogWarning(
                    "Image save outcome uncertain for recipe {RecipeId}",
                    recipe.Id);
            }

            throw;
        }

        cache.ForgetRecipe(slug);

        logger.LogInformation(
            "Admin {UserId} added a cropped image to recipe {RecipeId}",
            adminId,
            recipe.Id);

        return RecipeGalleryResult.Saved(recipe);
    }

    public async Task<RecipeGalleryResult> RecropAsync(
        Guid adminId,
        string slug,
        int imageId,
        string? version,
        ImageCrop crop,
        CancellationToken ct)
    {
        if (crop is null || !crop.IsValid())
            return RecipeGalleryResult.Failed(
                "invalid_crop");

        var recipe = await recipes.GetBySlugAsync(
            slug, ct);

        if (recipe is null)
            return RecipeGalleryResult.Failed(
                "not_found");

        if (RecipeGalleryResult.Snapshot(recipe).Version
            != version)
        {
            return RecipeGalleryResult.Failed(
                "gallery_changed");
        }

        var image = recipe.Images.FirstOrDefault(
            i => i.Id == imageId);

        if (image is null)
            return RecipeGalleryResult.Failed(
                "not_found");

        if (image.SourceImageId is not { } sourceId ||
            sourceId == Guid.Empty)
        {
            return RecipeGalleryResult.Failed(
                "source_unavailable");
        }

        var source = await media.ReadSourceImageAsync(
            sourceId, ct);

        if (source is null)
            return RecipeGalleryResult.Failed(
                "source_unavailable");

        var cropped = await processor.ProcessCropAsync(
            source,
            crop,
            false,
            ct);

        if (!cropped.Succeeded ||
            cropped.Thumb is null)
        {
            return RecipeGalleryResult.Failed(
                cropped.ErrorCode ?? "invalid_image");
        }

        var oldPath = image.ImagePath;

        string? newPath = null;

        var databaseWriteStarted = false;

        try
        {
            newPath = await media.SaveRecipeImageAsync(
                cropped.Main!,
                cropped.Thumb,
                clock.GetUtcNow().UtcDateTime,
                ct);

            image.ImagePath = newPath;

            image.CropCenterX = crop.CenterX;
            image.CropCenterY = crop.CenterY;
            image.CropZoom = crop.Zoom;

            SyncCover(recipe);

            ct.ThrowIfCancellationRequested();

            databaseWriteStarted = true;

            await recipes.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            if (newPath is not null)
                media.DeleteRecipeImage(newPath);

            return RecipeGalleryResult.Failed(
                "gallery_changed");
        }
        catch
        {
            if (!databaseWriteStarted)
            {
                if (newPath is not null)
                    media.DeleteRecipeImage(newPath);
            }
            else
            {
                logger.LogWarning(
                    "Image recrop outcome uncertain for recipe {RecipeId}",
                    recipe.Id);
            }

            throw;
        }

        // The new image is committed. Invalidate cached
        // recipe data before removing the old image.
        cache.ForgetRecipe(slug);

        media.DeleteRecipeImage(oldPath);

        logger.LogInformation(
            "Admin {UserId} recropped image {ImageId} for recipe {RecipeId}",
            adminId,
            imageId,
            recipe.Id);

        return RecipeGalleryResult.Saved(recipe);
    }

    public async Task<(byte[] Image, ImageCrop Crop)?>
        GetSourceAsync(
            string slug,
            int imageId,
            CancellationToken ct)
    {
        var recipe = await recipes.GetBySlugAsync(
            slug, ct);

        if (recipe is null)
            return null;

        var image = recipe.Images.FirstOrDefault(
            i => i.Id == imageId);

        if (image is null ||
            image.SourceImageId is not { } sourceId ||
            sourceId == Guid.Empty)
        {
            return null;
        }

        if (image.CropCenterX is not { } centerX ||
            image.CropCenterY is not { } centerY ||
            image.CropZoom is not { } zoom)
        {
            return null;
        }

        var crop = new ImageCrop(
            centerX, centerY, zoom);

        if (!crop.IsValid())
            return null;

        var source = await media.ReadSourceImageAsync(
            sourceId, ct);

        if (source is null)
            return null;

        return (source, crop);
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
