using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EmmaLykkeMadBlogApi.Migrations
{
    /// <inheritdoc />
    public partial class RecipeGalleryConstraints : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE recipe
                SET image_alt = title
                WHERE image_path IS NOT NULL
                  AND (image_alt IS NULL OR BTRIM(image_alt) = '');

                INSERT INTO recipe_image
                    (recipe_id, image_path, image_alt, sort_order)
                SELECT id, image_path, image_alt, 0
                FROM recipe
                WHERE image_path IS NOT NULL
                  AND NOT EXISTS (
                      SELECT 1 FROM recipe_image
                      WHERE recipe_image.recipe_id = recipe.id
                  );
                """);

            migrationBuilder.AddCheckConstraint(
                name: "CK_recipe_image_sort_order",
                table: "recipe_image",
                sql: "sort_order >= 0 AND sort_order < 10");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_recipe_image_sort_order",
                table: "recipe_image");
        }
    }
}
