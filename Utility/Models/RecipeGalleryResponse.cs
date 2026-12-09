namespace EmmaLykkeMadBlog.Utility.Models;

public record RecipeGalleryResponse(
    string Version,
    IReadOnlyList<RecipeImageResponse> Images);