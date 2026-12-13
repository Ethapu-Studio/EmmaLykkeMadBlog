namespace EmmaLykkeMadBlog.DTOs;

// Browser form values remain text until validated by the mapper.
// Internal recipe metadata is never trusted from the browser.
public sealed class AdminRecipeReferenceRow
{
    public string? Kind { get; set; }

    public string? RecipeId { get; set; }

    public string? ArticleId { get; set; }

    public string? Url { get; set; }

    public string? Title { get; set; }

    public string? DurationMinutes { get; set; }

    public bool IsEmpty() =>
        string.IsNullOrWhiteSpace(Kind) &&
        string.IsNullOrWhiteSpace(RecipeId) &&
        string.IsNullOrWhiteSpace(ArticleId) &&
        string.IsNullOrWhiteSpace(Url) &&
        string.IsNullOrWhiteSpace(Title) &&
        string.IsNullOrWhiteSpace(DurationMinutes);
}
