using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace EmmaLykkeMadBlogApi.Migrations
{
    /// <inheritdoc />
    public partial class AddBlogFoundation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "blog_article",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    slug = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    is_featured = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    published_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_blog_article", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "blog_category",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    slug = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_blog_category", x => x.id);
                    table.CheckConstraint("CK_blog_category_sort_order", "sort_order >= 0");
                });

            migrationBuilder.CreateTable(
                name: "blog_image_source",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    width = table.Column<int>(type: "integer", nullable: false),
                    height = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_blog_image_source", x => x.id);
                    table.CheckConstraint("CK_blog_source_dimensions", "width > 0 AND height > 0 AND CAST(width AS bigint) * height <= 100000000");
                });

            migrationBuilder.CreateTable(
                name: "blog_article_revision",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    article_id = table.Column<int>(type: "integer", nullable: false),
                    state = table.Column<int>(type: "integer", nullable: false),
                    title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    short_description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    category_id = table.Column<int>(type: "integer", nullable: true),
                    seo_title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    seo_description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    reading_minutes = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_blog_article_revision", x => x.id);
                    table.CheckConstraint("CK_blog_revision_reading_minutes", "reading_minutes >= 0");
                    table.CheckConstraint("CK_blog_revision_state", "state IN (0, 1)");
                    table.ForeignKey(
                        name: "FK_blog_article_revision_blog_article_article_id",
                        column: x => x.article_id,
                        principalTable: "blog_article",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_blog_article_revision_blog_category_category_id",
                        column: x => x.category_id,
                        principalTable: "blog_category",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "blog_content_block",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    revision_id = table.Column<int>(type: "integer", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    block_type = table.Column<int>(type: "integer", nullable: false),
                    content_json = table.Column<string>(type: "jsonb", nullable: false),
                    recipe_id = table.Column<int>(type: "integer", nullable: true),
                    referenced_article_id = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_blog_content_block", x => x.id);
                    table.UniqueConstraint("AK_blog_content_block_revision_id_id", x => new { x.revision_id, x.id });
                    table.CheckConstraint("CK_blog_block_content", "jsonb_typeof(content_json) = 'object'");
                    table.CheckConstraint("CK_blog_block_reference", "(recipe_id IS NULL OR block_type = 6) AND (referenced_article_id IS NULL OR block_type = 7)");
                    table.CheckConstraint("CK_blog_block_sort_order", "sort_order >= 0");
                    table.CheckConstraint("CK_blog_block_type", "block_type BETWEEN 1 AND 11");
                    table.ForeignKey(
                        name: "FK_blog_content_block_blog_article_referenced_article_id",
                        column: x => x.referenced_article_id,
                        principalTable: "blog_article",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_blog_content_block_blog_article_revision_revision_id",
                        column: x => x.revision_id,
                        principalTable: "blog_article_revision",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_blog_content_block_recipe_recipe_id",
                        column: x => x.recipe_id,
                        principalTable: "recipe",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "blog_image",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    revision_id = table.Column<int>(type: "integer", nullable: false),
                    block_id = table.Column<int>(type: "integer", nullable: true),
                    source_image_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    format = table.Column<int>(type: "integer", nullable: false),
                    image_alt = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    caption = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    image_path = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    crop_center_x = table.Column<double>(type: "double precision", nullable: false),
                    crop_center_y = table.Column<double>(type: "double precision", nullable: false),
                    crop_zoom = table.Column<double>(type: "double precision", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_blog_image", x => x.id);
                    table.CheckConstraint("CK_blog_cover_sort_order", "block_id IS NOT NULL OR sort_order = 0");
                    table.CheckConstraint("CK_blog_image_crop", "crop_center_x BETWEEN 0 AND 1 AND crop_center_y BETWEEN 0 AND 1 AND crop_zoom BETWEEN 1 AND 4");
                    table.CheckConstraint("CK_blog_image_format", "format BETWEEN 1 AND 4");
                    table.CheckConstraint("CK_blog_image_sort_order", "sort_order >= 0");
                    table.ForeignKey(
                        name: "FK_blog_image_blog_article_revision_revision_id",
                        column: x => x.revision_id,
                        principalTable: "blog_article_revision",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_blog_image_blog_content_block_revision_id_block_id",
                        columns: x => new { x.revision_id, x.block_id },
                        principalTable: "blog_content_block",
                        principalColumns: new[] { "revision_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_blog_image_blog_image_source_source_image_id",
                        column: x => x.source_image_id,
                        principalTable: "blog_image_source",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_blog_article_slug",
                table: "blog_article",
                column: "slug",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_blog_article_revision_article_id_state",
                table: "blog_article_revision",
                columns: new[] { "article_id", "state" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_blog_article_revision_category_id",
                table: "blog_article_revision",
                column: "category_id");

            migrationBuilder.CreateIndex(
                name: "IX_blog_category_name",
                table: "blog_category",
                column: "name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_blog_category_slug",
                table: "blog_category",
                column: "slug",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_blog_content_block_recipe_id",
                table: "blog_content_block",
                column: "recipe_id");

            migrationBuilder.CreateIndex(
                name: "IX_blog_content_block_referenced_article_id",
                table: "blog_content_block",
                column: "referenced_article_id");

            migrationBuilder.CreateIndex(
                name: "IX_blog_content_block_revision_id_sort_order",
                table: "blog_content_block",
                columns: new[] { "revision_id", "sort_order" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_blog_image_revision_id",
                table: "blog_image",
                column: "revision_id",
                unique: true,
                filter: "block_id IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_blog_image_revision_id_block_id_sort_order",
                table: "blog_image",
                columns: new[] { "revision_id", "block_id", "sort_order" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_blog_image_source_image_id",
                table: "blog_image",
                column: "source_image_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "blog_image");

            migrationBuilder.DropTable(
                name: "blog_content_block");

            migrationBuilder.DropTable(
                name: "blog_image_source");

            migrationBuilder.DropTable(
                name: "blog_article_revision");

            migrationBuilder.DropTable(
                name: "blog_article");

            migrationBuilder.DropTable(
                name: "blog_category");
        }
    }
}
