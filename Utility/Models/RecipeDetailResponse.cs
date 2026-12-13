namespace EmmaLykkeMadBlog.Utility.Models;

// Everything the recipe page needs, in one call.
public record RecipeDetailResponse(
    string Slug,
    string Title,
    string ShortDescription,
    string? Introduction,
    string CategoryName,
    string CategorySlug,
    string? ImagePath,
    string? ImageAlt,
    int PrepMinutes,
    int CookMinutes,
    int TotalMinutes,
    int Servings,
    DateTime? PublishedAt,
    IReadOnlyList<RecipeIngredientGroupResponse> IngredientGroups,
    IReadOnlyList<RecipeStepResponse> Steps,
    IReadOnlyList<string> Tags,
    RecipeNutritionResponse Nutrition)
{
    public IReadOnlyList<RecipeImageResponse> Images { get; init; } = [];

    // Keep the existing Tags collection for compatibility.
    public IReadOnlyList<RecipeTagResponse> TagItems { get; init; } = [];

    public IReadOnlyList<RecipeReferenceResponse> References { get; init; } = [];

    // Practical tips for the "Tips og Tricks" section. Empty when the recipe has none.
    public IReadOnlyList<string> Tips { get; init; } = [];
}