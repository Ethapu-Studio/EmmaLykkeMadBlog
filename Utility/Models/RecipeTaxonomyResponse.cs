namespace EmmaLykkeMadBlog.Utility.Models;

public sealed record PublicRecipeTagResponse(
    string Name,
    string Slug,
    int RecipeCount);

public sealed record RecipeTaxonomyResponse(
    IReadOnlyList<RecipeCategoryResponse> Categories,
    IReadOnlyList<PublicRecipeTagResponse> Tags);
