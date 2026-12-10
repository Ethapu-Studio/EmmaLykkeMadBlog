using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.DTOs;

// Server-side only. Never included in public recipe data.
public sealed record RecipeImageSourceResponse(
    byte[] Image,
    ImageCrop Crop);
