namespace EmmaLykkeMadBlog.Utility.Models;

// Lightweight recipe selection for the administration form.
// Draft information is never returned by public endpoints.
public sealed record AdminRecipeReferenceOption(
    int Id,
    string Slug,
    string Title,
    int TotalMinutes,
    string? ImagePath,
    bool IsPublished);

// Public reference summary. Internal recipe information
// is projected directly from the referenced recipe.
public sealed record RecipeReferenceResponse(
    string Kind,
    string Title,
    int DurationMinutes,
    string? Slug,
    string? ImagePath,
    string? Url,
    int SortOrder);

public static class RecipeReferenceKinds
{
    public const string Recipe = "recipe";
    public const string Article = "article";
    public const string External = "external";
}
