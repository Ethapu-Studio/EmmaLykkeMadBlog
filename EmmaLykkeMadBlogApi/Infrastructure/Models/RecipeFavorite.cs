using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations.Schema;

namespace EmmaLykkeMadBlog.Infrastructure.Models;

// One row means one signed-in user has favorited one recipe.
// Private to the user: never returned by public endpoints.
// Not related to Recipe.IsFavorite, which is the administrator's "Emmas Favoritter" selection.
[Table("recipe_favorite")]
[PrimaryKey(nameof(UserId), nameof(RecipeId))]
[Index(nameof(RecipeId))]
public class RecipeFavorite
{
    [Column("user_id")]
    public Guid UserId { get; set; }

    [ForeignKey(nameof(UserId))]
    public AppUser User { get; set; } = null!;

    [Column("recipe_id")]
    public int RecipeId { get; set; }

    [ForeignKey(nameof(RecipeId))]
    public Recipe Recipe { get; set; } = null!;

    [Column("created_at")]
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
