using System.ComponentModel.DataAnnotations.Schema;

namespace EmmaLykkeMadBlog.Infrastructure.Models;

/// <summary>
/// An explicitly selected blog article in a recipe's
/// ordered reference collection.
/// </summary>
[Table("recipe_article_reference")]
public sealed class RecipeArticleReference
{
    [Column("recipe_id")]
    public int RecipeId { get; set; }

    [Column("referenced_article_id")]
    public int ReferencedArticleId { get; set; }

    [Column("sort_order")]
    public int SortOrder { get; set; }

    public Recipe Recipe { get; set; } = null!;

    public BlogArticle ReferencedArticle { get; set; } = null!;
}
