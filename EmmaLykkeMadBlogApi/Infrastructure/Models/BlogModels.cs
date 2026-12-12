using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;
using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Infrastructure.Models;

[Table("blog_category")]
[Index(nameof(Name), IsUnique = true)]
[Index(nameof(Slug), IsUnique = true)]
public sealed class BlogCategory
{
    [Key, Column("id")]
    public int Id { get; set; }

    [Required, MaxLength(100), Column("name")]
    public string Name { get; set; } = null!;

    [Required, MaxLength(100), Column("slug")]
    public string Slug { get; set; } = null!;

    [Column("sort_order")]
    public int SortOrder { get; set; }
}

[Table("blog_article")]
[Index(nameof(Slug), IsUnique = true)]
public sealed class BlogArticle
{
    [Key, Column("id")]
    public int Id { get; set; }

    [Required, MaxLength(200), Column("slug")]
    public string Slug { get; set; } = null!;

    [Column("is_featured")]
    public bool IsFeatured { get; set; }

    [Column("created_at")]
    public DateTime CreatedAt { get; set; }

    [Column("published_at")]
    public DateTime? PublishedAt { get; set; }

    public List<BlogArticleRevision> Revisions { get; set; } = new();
}

[Table("blog_article_revision")]
[Index(nameof(ArticleId), nameof(State), IsUnique = true)]
public sealed class BlogArticleRevision
{
    [Key, Column("id")]
    public int Id { get; set; }

    [Column("article_id")]
    public int ArticleId { get; set; }

    public BlogArticle Article { get; set; } = null!;

    [Column("state")]
    public BlogRevisionState State { get; set; }

    [Required, MaxLength(200), Column("title")]
    public string Title { get; set; } = "";

    [Required, MaxLength(500), Column("short_description")]
    public string ShortDescription { get; set; } = "";

    [Column("category_id")]
    public int? CategoryId { get; set; }

    public BlogCategory? Category { get; set; }

    [MaxLength(200), Column("seo_title")]
    public string? SeoTitle { get; set; }

    [MaxLength(500), Column("seo_description")]
    public string? SeoDescription { get; set; }

    [Column("reading_minutes")]
    public int ReadingMinutes { get; set; }

    [Column("created_at")]
    public DateTime CreatedAt { get; set; }

    [Column("updated_at")]
    [ConcurrencyCheck]
    public DateTime UpdatedAt { get; set; }

    public List<BlogContentBlock> Blocks { get; set; } = new();

    public List<BlogImage> Images { get; set; } = new();
}

[Table("blog_content_block")]
[Index(nameof(RevisionId), nameof(SortOrder), IsUnique = true)]
public sealed class BlogContentBlock
{
    [Key, Column("id")]
    public int Id { get; set; }

    [Column("revision_id")]
    public int RevisionId { get; set; }

    public BlogArticleRevision Revision { get; set; } = null!;

    [Column("sort_order")]
    public int SortOrder { get; set; }

    [Column("block_type")]
    public BlogBlockType BlockType { get; set; }

    // Versioned, validated, type-specific content and layout.
    // Never render this as unrestricted HTML.
    [Required, Column("content_json", TypeName = "jsonb")]
    public string ContentJson { get; set; } = "{}";

    [Column("recipe_id")]
    public int? RecipeId { get; set; }

    public Recipe? Recipe { get; set; }

    [Column("referenced_article_id")]
    public int? ReferencedArticleId { get; set; }

    public BlogArticle? ReferencedArticle { get; set; }

    public List<BlogImage> Images { get; set; } = new();
}

[Table("blog_image_source")]
public sealed class BlogImageSource
{
    // Corresponds to a privately stored source photograph.
    [Key, Column("id")]
    public Guid Id { get; set; }

    [Column("width")]
    public int Width { get; set; }

    [Column("height")]
    public int Height { get; set; }

    [Column("created_at")]
    public DateTime CreatedAt { get; set; }
}

[Table("blog_image")]
[Index(nameof(RevisionId), nameof(BlockId), nameof(SortOrder),
    IsUnique = true)]
public sealed class BlogImage
{
    [Key, Column("id")]
    public int Id { get; set; }

    [Column("revision_id")]
    public int RevisionId { get; set; }

    public BlogArticleRevision Revision { get; set; } = null!;

    // Null identifies the revision's cover photograph.
    [Column("block_id")]
    public int? BlockId { get; set; }

    public BlogContentBlock? Block { get; set; }

    [Column("source_image_id")]
    public Guid SourceImageId { get; set; }

    public BlogImageSource SourceImage { get; set; } = null!;

    [Column("sort_order")]
    public int SortOrder { get; set; }

    [Column("format")]
    public BlogImageFormat Format { get; set; }

    [Required, MaxLength(200), Column("image_alt")]
    public string ImageAlt { get; set; } = "";

    [MaxLength(500), Column("caption")]
    public string? Caption { get; set; }

    // Draft image data is not exposed as public media.
    [MaxLength(500), Column("image_path")]
    public string? ImagePath { get; set; }

    [Column("crop_center_x")]
    public double CropCenterX { get; set; } = 0.5;

    [Column("crop_center_y")]
    public double CropCenterY { get; set; } = 0.5;

    [Column("crop_zoom")]
    public double CropZoom { get; set; } = 1.0;
}
