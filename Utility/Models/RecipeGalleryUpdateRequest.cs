namespace EmmaLykkeMadBlog.Utility.Models;

public class RecipeGalleryUpdateRequest
{
    public string Version { get; set; } = "";
    public List<RecipeGalleryItemRequest> Images { get; set; } = [];
}

public record RecipeGalleryItemRequest(int Id, string ImageAlt);