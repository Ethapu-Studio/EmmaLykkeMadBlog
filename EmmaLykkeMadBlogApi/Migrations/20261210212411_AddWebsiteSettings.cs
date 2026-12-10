using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EmmaLykkeMadBlogApi.Migrations
{
    /// <inheritdoc />
    public partial class AddWebsiteSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "website_settings",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    primary_color = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    primary_hover_color = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    header_background = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    page_background = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    surface_color = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    muted_color = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    border_color = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_website_settings", x => x.id);
                    table.CheckConstraint("CK_website_settings_singleton", "id = 1");
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "website_settings");
        }
    }
}
