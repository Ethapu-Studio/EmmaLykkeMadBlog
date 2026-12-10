using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Services.Interfaces;

public interface IRecipeImageService
{
    Task<RecipeGalleryResult> AppendAsync(
        Guid adminId, string slug, string? alt, string? version,
        Stream body, CancellationToken ct);

    Task<RecipeGalleryResult> AppendCroppedAsync(
        Guid adminId,
        string slug,
        string? alt,
        string? version,
        Stream body,
        ImageCrop crop,
        CancellationToken ct);

    Task<RecipeGalleryResult> RecropAsync(
        Guid adminId,
        string slug,
        int imageId,
        string? version,
        ImageCrop crop,
        CancellationToken ct);

    Task<(byte[] Image, ImageCrop Crop)?> GetSourceAsync(
        string slug,
        int imageId,
        CancellationToken ct);

    Task<RecipeGalleryResult> UpdateAsync(
        Guid adminId, string slug,
        RecipeGalleryUpdateRequest request, CancellationToken ct);
}
