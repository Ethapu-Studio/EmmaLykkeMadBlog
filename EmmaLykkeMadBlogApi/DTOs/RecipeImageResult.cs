namespace EmmaLykkeMadBlog.DTOs;

// The new image path, or an error code ("not_found" means the recipe does not exist).
public record RecipeImageResult(string? ImagePath, string? ErrorCode)
{
    public static RecipeImageResult Saved(string imagePath) => new(imagePath, null);

    public static RecipeImageResult Failed(string code) => new(null, code);
}