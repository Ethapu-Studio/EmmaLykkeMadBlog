using System.ComponentModel.DataAnnotations;

namespace EmmaLykkeMadBlog.Utility.Models;

// Query string for the public recipe list. Invalid input is rejected with 400 before the service runs.
public class RecipeListRequest : IValidatableObject
{
    [StringLength(100)]
    public string? Search { get; set; }

    [StringLength(100)]
    [RegularExpression("^[a-z0-9-]+$")]
    public string? Category { get; set; }

    // Repeated query parameters select multiple tags.
    // Every selected tag must exist on a matching recipe.
    [MaxLength(100)]
    public string[] Tag { get; set; } = [];

    [EnumDataType(typeof(RecipeSort))]
    public RecipeSort? Sort { get; set; }

    [Range(1, 1000)]
    public int Page { get; set; } = 1;

    public IEnumerable<ValidationResult> Validate(
        ValidationContext validationContext)
    {
        if (Tag is null)
            yield break;

        foreach (var slug in Tag)
        {
            if (string.IsNullOrWhiteSpace(slug) ||
                slug.Length > 100 ||
                !System.Text.RegularExpressions.Regex.IsMatch(
                    slug, "\\A[a-z0-9-]+\\z"))
            {
                yield return new ValidationResult(
                    "Invalid tag slug.",
                    [nameof(Tag)]);

                yield break;
            }
        }
    }
}