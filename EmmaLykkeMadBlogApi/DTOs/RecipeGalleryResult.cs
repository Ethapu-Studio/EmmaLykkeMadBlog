using System.Security.Cryptography;
using System.Text.Json;
using EmmaLykkeMadBlog.Infrastructure.Models;
using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.DTOs;

public record RecipeGalleryResult(
    RecipeGalleryResponse? Gallery, string? ErrorCode)
{
    public static RecipeGalleryResult Failed(string code) =>
        new(null, code);

    public static RecipeGalleryResult Saved(Recipe recipe) =>
        new(Snapshot(recipe), null);

    public static RecipeGalleryResponse Snapshot(Recipe recipe)
    {
        var images = recipe.Images
            .OrderBy(i => i.SortOrder)
            .ThenBy(i => i.Id)
            .Select(i => new RecipeImageResponse(
                i.Id, i.ImagePath, i.ImageAlt, i.SortOrder))
            .ToList();

        var version = Convert.ToHexString(
            SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(images)));

        return new RecipeGalleryResponse(version, images);
    }
}