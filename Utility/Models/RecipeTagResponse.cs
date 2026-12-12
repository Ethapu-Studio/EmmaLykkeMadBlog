namespace EmmaLykkeMadBlog.Utility.Models;

// Public recipe tag. The slug remains stable when its name changes.
public sealed record RecipeTagResponse(
    string Name,
    string Slug);
