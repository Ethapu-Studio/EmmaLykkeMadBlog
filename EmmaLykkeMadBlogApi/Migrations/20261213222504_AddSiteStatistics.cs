using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EmmaLykkeMadBlogApi.Migrations
{
    /// <inheritdoc />
    public partial class AddSiteStatistics : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "blog_view_daily",
                columns: table => new
                {
                    blog_article_id = table.Column<int>(type: "integer", nullable: false),
                    view_date = table.Column<DateOnly>(type: "date", nullable: false),
                    views = table.Column<int>(type: "integer", nullable: false),
                    unique_visitors = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_blog_view_daily", x => new { x.blog_article_id, x.view_date });
                    table.ForeignKey(
                        name: "FK_blog_view_daily_blog_article_blog_article_id",
                        column: x => x.blog_article_id,
                        principalTable: "blog_article",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "crawler_visit_daily",
                columns: table => new
                {
                    crawler_name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    visit_date = table.Column<DateOnly>(type: "date", nullable: false),
                    requests = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_crawler_visit_daily", x => new { x.crawler_name, x.visit_date });
                });

            migrationBuilder.CreateTable(
                name: "site_visit_daily",
                columns: table => new
                {
                    visit_date = table.Column<DateOnly>(type: "date", nullable: false),
                    page_views = table.Column<int>(type: "integer", nullable: false),
                    consented_page_views = table.Column<int>(type: "integer", nullable: false),
                    unique_visitors = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_site_visit_daily", x => x.visit_date);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "blog_view_daily");

            migrationBuilder.DropTable(
                name: "crawler_visit_daily");

            migrationBuilder.DropTable(
                name: "site_visit_daily");
        }
    }
}
