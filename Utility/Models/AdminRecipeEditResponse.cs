namespace EmmaLykkeMadBlog.Utility.Models;

// One recipe in the shape of the form, so the edit page can fill itself. Drafts are included.
public record AdminRecipeEditResponse(
    string Slug,
    string? ImagePath, 
    AdminRecipeSaveRequest Recipe)
{
    public IReadOnlyList<RecipeImageResponse> Images { get; init; } = [];
    public string GalleryVersion { get; init; } = "";
}