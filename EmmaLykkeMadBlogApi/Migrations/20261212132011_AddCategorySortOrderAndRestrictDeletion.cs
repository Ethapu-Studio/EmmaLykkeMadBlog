using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EmmaLykkeMadBlogApi.Migrations
{
    /// <inheritdoc />
    public partial class AddCategorySortOrderAndRestrictDeletion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_recipe_category_category_id",
                table: "recipe");

            migrationBuilder.AddColumn<int>(
                name: "sort_order",
                table: "category",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddCheckConstraint(
                name: "CK_category_sort_order",
                table: "category",
                sql: "sort_order >= 0");

            migrationBuilder.AddForeignKey(
                name: "FK_recipe_category_category_id",
                table: "recipe",
                column: "category_id",
                principalTable: "category",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_recipe_category_category_id",
                table: "recipe");

            migrationBuilder.DropCheckConstraint(
                name: "CK_category_sort_order",
                table: "category");

            migrationBuilder.DropColumn(
                name: "sort_order",
                table: "category");

            migrationBuilder.AddForeignKey(
                name: "FK_recipe_category_category_id",
                table: "recipe",
                column: "category_id",
                principalTable: "category",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
