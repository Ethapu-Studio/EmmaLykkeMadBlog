using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EmmaLykkeMadBlogApi.Migrations
{
    /// <inheritdoc />
    public partial class AddRecipeArticleReferences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "recipe_article_reference",
                columns: table => new
                {
                    recipe_id = table.Column<int>(type: "integer", nullable: false),
                    referenced_article_id = table.Column<int>(type: "integer", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_recipe_article_reference", x => new { x.recipe_id, x.referenced_article_id });
                    table.CheckConstraint("CK_recipe_article_reference_sort_order", "sort_order >= 0");
                    table.ForeignKey(
                        name: "FK_recipe_article_reference_blog_article_referenced_article_id",
                        column: x => x.referenced_article_id,
                        principalTable: "blog_article",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_recipe_article_reference_recipe_recipe_id",
                        column: x => x.recipe_id,
                        principalTable: "recipe",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_recipe_article_reference_recipe_id_sort_order",
                table: "recipe_article_reference",
                columns: new[] { "recipe_id", "sort_order" });

            migrationBuilder.CreateIndex(
                name: "IX_recipe_article_reference_referenced_article_id",
                table: "recipe_article_reference",
                column: "referenced_article_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "recipe_article_reference");
        }
    }
}
