namespace EmmaLykkeMadBlog.Utility.Models;

public record RecipeImageResponse(
    int Id,
    string ImagePath,
    string ImageAlt,
    int SortOrder);