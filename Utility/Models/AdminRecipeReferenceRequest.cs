namespace EmmaLykkeMadBlog.Utility.Models;

// A reference is an internal recipe, an internal blog article, or an external link.
// Its position in the request collection determines display order.
public sealed class AdminRecipeReferenceRequest
{
    public int? RecipeId { get; set; }

    public int? ArticleId { get; set; }

    public string? Url { get; set; }

    public string? Title { get; set; }

    public int? DurationMinutes { get; set; }
}

public static class RecipeReferenceRules
{
    public const int MaxReferences = 5;

    public const int MaxTitleLength = 200;

    public const int MaxUrlLength = 2048;

    public const int MinDurationMinutes = 1;

    public const int MaxDurationMinutes = 2880;
}
