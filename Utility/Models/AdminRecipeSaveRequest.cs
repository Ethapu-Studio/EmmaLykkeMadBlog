namespace EmmaLykkeMadBlog.Utility.Models;

// Used to create a recipe now, and to update one later. Every rule is checked in the API, never in the form.
public class AdminRecipeSaveRequest
{
    public string Title { get; set; } = "";
    public string ShortDescription { get; set; } = "";
    public string? Introduction { get; set; }
    public string CategorySlug { get; set; } = "";

    // Null preserves existing associations when updating.
    // An empty collection explicitly removes all tags.
    public List<int>? TagIds { get; set; }

    // Ordered internal recipes and external resources.
    // Null preserves existing references when updating.
    // An empty collection explicitly removes all references.
    public List<AdminRecipeReferenceRequest>? References { get; set; }

    public int PrepMinutes { get; set; }
    public int CookMinutes { get; set; }
    public int Servings { get; set; } = 4;

    // Nutrition per serving, all optional.
    public decimal? Calories { get; set; }
    public decimal? ProteinG { get; set; }
    public decimal? CarbsG { get; set; }
    public decimal? FatG { get; set; }
    public decimal? FiberG { get; set; }
    public decimal? SugarG { get; set; }
    public decimal? SaltG { get; set; }
    public decimal? SaturatedFatG { get; set; }

    public bool IsPublished { get; set; }
    public bool IsFavorite { get; set; }
    public string? ImageAlt { get; set; }

    public List<AdminRecipeIngredientRequest> Ingredients { get; set; } = new();
    public List<string> Steps { get; set; } = new();

    // Practical tips, one per row. Empty rows are ignored. Replaced as a whole when saving.
    public List<string> Tips { get; set; } = new();
}