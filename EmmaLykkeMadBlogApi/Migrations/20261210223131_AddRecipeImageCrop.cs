using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EmmaLykkeMadBlogApi.Migrations
{
    /// <inheritdoc />
    public partial class AddRecipeImageCrop : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(
                name: "crop_center_x",
                table: "recipe_image",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "crop_center_y",
                table: "recipe_image",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "crop_zoom",
                table: "recipe_image",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "source_image_id",
                table: "recipe_image",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "crop_center_x",
                table: "recipe_image");

            migrationBuilder.DropColumn(
                name: "crop_center_y",
                table: "recipe_image");

            migrationBuilder.DropColumn(
                name: "crop_zoom",
                table: "recipe_image");

            migrationBuilder.DropColumn(
                name: "source_image_id",
                table: "recipe_image");
        }
    }
}
