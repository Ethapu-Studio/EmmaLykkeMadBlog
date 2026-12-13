using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EmmaLykkeMadBlog.Infrastructure.Models
{
    [Table("recipe_tip")]
    [Index(nameof(RecipeId), nameof(SortOrder), IsUnique = true)]
    public class RecipeTip
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        // foreign key to Recipe.Id
        [Required]
        [Column("recipe_id")]
        public int RecipeId { get; set; }

        [ForeignKey(nameof(RecipeId))]
        public Recipe Recipe { get; set; } = null!;

        [Required]
        [Column("sort_order")]
        public int SortOrder { get; set; }

        [Required]
        [MaxLength(500)]
        [Column("tip_text")]
        public string Text { get; set; } = null!;
    }
}
