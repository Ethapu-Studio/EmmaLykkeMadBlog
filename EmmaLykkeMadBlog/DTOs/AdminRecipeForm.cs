namespace EmmaLykkeMadBlog.DTOs;

// The add/edit form exactly as the browser posts it. Everything is text until AdminRecipeFormMapper reads it,
// so a typo like "abc" gets a message instead of breaking the page.
public class AdminRecipeForm
{
    public string? Title { get; set; }
    public string? ShortDescription { get; set; }
    public string? Introduction { get; set; }
    public string? CategorySlug { get; set; }

    // Distinguish an empty selection from an older form.
    public bool TagsPresent { get; set; }

    public List<string> TagIds { get; set; } = new();

    // Distinguish an omitted reference editor from
    // an explicitly emptied reference selection.
    public bool ReferencesPresent { get; set; }

    public List<AdminRecipeReferenceRow> References { get; set; } = new();

    public string? PrepMinutes { get; set; }
    public string? CookMinutes { get; set; }
    public string? Servings { get; set; } = "4";

    public string? Calories { get; set; }
    public string? ProteinG { get; set; }
    public string? CarbsG { get; set; }
    public string? FatG { get; set; }
    public string? FiberG { get; set; }
    public string? SugarG { get; set; }
    public string? SaltG { get; set; }
    public string? SaturatedFatG { get; set; }

    public bool IsPublished { get; set; }
    public bool IsFavorite { get; set; }
    
    // The picture: the file itself arrives as the form file "ImageFile" and is read from the request, not from here.
    public string? ImageAlt { get; set; }
    public bool RemoveImage { get; set; }
    public List<AdminIngredientRow> Ingredients { get; set; } = new();
    public List<string> Steps { get; set; } = new();

    // Practical tips, one per row. Optional.
    public List<string> Tips { get; set; } = new();

    // The form always starts with a few empty rows to type in.
    public void EnsureRows(int minimum = 3)
    {
        while (Ingredients.Count < minimum) Ingredients.Add(new AdminIngredientRow());
        while (Steps.Count < minimum) Steps.Add("");
    }
} 