using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EmmaLykkeMadBlogApi.Migrations
{
    /// <inheritdoc />
    public partial class AddRecipeReferences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "recipe_reference",
                columns: table => new
                {
                    recipe_id = table.Column<int>(type: "integer", nullable: false),
                    referenced_recipe_id = table.Column<int>(type: "integer", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_recipe_reference", x => new { x.recipe_id, x.referenced_recipe_id });
                    table.CheckConstraint("CK_recipe_reference_not_self", "recipe_id <> referenced_recipe_id");
                    table.CheckConstraint("CK_recipe_reference_sort_order", "sort_order >= 0");
                    table.ForeignKey(
                        name: "FK_recipe_reference_recipe_recipe_id",
                        column: x => x.recipe_id,
                        principalTable: "recipe",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_recipe_reference_recipe_referenced_recipe_id",
                        column: x => x.referenced_recipe_id,
                        principalTable: "recipe",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_recipe_reference_recipe_id_sort_order",
                table: "recipe_reference",
                columns: new[] { "recipe_id", "sort_order" });

            migrationBuilder.CreateIndex(
                name: "IX_recipe_reference_referenced_recipe_id",
                table: "recipe_reference",
                column: "referenced_recipe_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "recipe_reference");
        }
    }
}
