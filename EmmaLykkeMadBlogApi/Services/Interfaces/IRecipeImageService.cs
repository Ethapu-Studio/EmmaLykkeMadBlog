using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Services.Interfaces;

public interface IRecipeImageService
{
    Task<RecipeGalleryResult> AppendAsync(
        Guid adminId, string slug, string? alt, string? version,
        Stream body, CancellationToken ct);

    Task<RecipeGalleryResult> UpdateAsync(
        Guid adminId, string slug,
        RecipeGalleryUpdateRequest request, CancellationToken ct);
}