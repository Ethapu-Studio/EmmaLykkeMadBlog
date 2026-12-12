using System.ComponentModel.DataAnnotations.Schema;

namespace EmmaLykkeMadBlog.Infrastructure.Models;

[Table("recipe_reference")]
public sealed class RecipeReference
{
    [Column("recipe_id")]
    public int RecipeId { get; set; }

    [Column("referenced_recipe_id")]
    public int ReferencedRecipeId { get; set; }

    [Column("sort_order")]
    public int SortOrder { get; set; }

    public Recipe Recipe { get; set; } = null!;

    public Recipe ReferencedRecipe { get; set; } = null!;
}
