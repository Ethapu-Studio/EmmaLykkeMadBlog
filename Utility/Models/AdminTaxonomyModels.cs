namespace EmmaLykkeMadBlog.Utility.Models;

public sealed record AdminTaxonomyItem(
    int Id,
    string Name,
    string Slug,
    int SortOrder,
    int RecipeCount,
    int PublishedRecipeCount);

public sealed record AdminTaxonomyResponse(
    IReadOnlyList<AdminTaxonomyItem> Categories,
    IReadOnlyList<AdminTaxonomyItem> Tags)
{
    // Kept separate from database categories and saved ordering.
    public AdminTaxonomyItem? AutomaticCategory { get; init; }
}

public sealed record AdminTaxonomyNameRequest(string? Name);

public sealed record AdminCategoryOrderRequest(
    IReadOnlyList<int>? CategoryIds,
    IReadOnlyList<int>? ExpectedCategoryIds);

public sealed record AdminTagDeleteRequest(
    bool ConfirmRemoveAssociations);
