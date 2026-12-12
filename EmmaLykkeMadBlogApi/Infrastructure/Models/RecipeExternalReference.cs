using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EmmaLykkeMadBlog.Infrastructure.Models;

[Table("recipe_external_reference")]
public sealed class RecipeExternalReference
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("recipe_id")]
    public int RecipeId { get; set; }

    [Required]
    [MaxLength(200)]
    [Column("title")]
    public string Title { get; set; } = null!;

    [Required]
    [MaxLength(2048)]
    [Column("url")]
    public string Url { get; set; } = null!;

    [Column("duration_minutes")]
    public int DurationMinutes { get; set; }

    [Column("sort_order")]
    public int SortOrder { get; set; }

    public Recipe Recipe { get; set; } = null!;
}
