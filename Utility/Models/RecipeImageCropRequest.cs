namespace EmmaLykkeMadBlog.Utility.Models;

public sealed record RecipeImageCropRequest(
    string? Version,
    ImageCrop? Crop);
