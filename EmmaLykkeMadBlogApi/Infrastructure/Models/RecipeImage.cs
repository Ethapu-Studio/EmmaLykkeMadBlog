using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EmmaLykkeMadBlog.Infrastructure.Models;

[Table("recipe_image")]
[Index(nameof(RecipeId), nameof(SortOrder))]
public class RecipeImage
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("recipe_id")]
    public int RecipeId { get; set; }

    [ForeignKey(nameof(RecipeId))]
    public Recipe Recipe { get; set; } = null!;

    [Required]
    [MaxLength(500)]
    [Column("image_path")]
    public string ImagePath { get; set; } = null!;

    [Required]
    [MaxLength(200)]
    [Column("image_alt")]
    public string ImageAlt { get; set; } = null!;

    [Column("sort_order")]
    public int SortOrder { get; set; }
}