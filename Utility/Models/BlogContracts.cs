namespace EmmaLykkeMadBlog.Utility.Models;

public static class BlogRules
{
    public const int MaxTitleLength = 200;
    public const int MaxDescriptionLength = 500;
    public const int MaxCategoryNameLength = 100;
    public const int MaxBlocks = 200;
    public const int MaxParagraphsPerBlock = 100;
    public const int MaxRunsPerParagraph = 200;
    public const int MaxRunLength = 10000;
    public const int MaxArticleTextLength = 250000;
    public const int MaxImages = 200;
    public const int MaxAltLength = 200;
    public const int MaxCaptionLength = 500;
    public const int MaxUrlLength = 2048;
    public const int MaxSourcesPerBlock = 50;
    public const int MaxTableRows = 50;
    public const int MaxTableColumns = 10;
    public const int MaxTableCellLength = 2000;
    public const int JsonBodyLimit = 4 * 1024 * 1024;
    public const int ContentVersion = 1;
    public const int WordsPerMinute = 200;
}

public enum BlogParagraphType
{
    Paragraph = 1,
    Bullet = 2,
    Numbered = 3
}

public enum BlogTextAlignment
{
    Left = 1,
    Center = 2,
    Right = 3
}

public enum BlogImagePosition
{
    Left = 1,
    Right = 2
}

public enum BlogColumnRatio
{
    Equal = 1,
    ImageNarrow = 2,
    ImageWide = 3
}

public enum BlogImageWidth
{
    Full = 1,
    Centered = 2
}

public sealed class BlogTextRun
{
    public string Text { get; set; } = "";
    public bool Bold { get; set; }
    public bool Italic { get; set; }
    public string? Link { get; set; }
}

public sealed class BlogParagraph
{
    public BlogParagraphType Type { get; set; } =
        BlogParagraphType.Paragraph;

    public BlogTextAlignment Alignment { get; set; } =
        BlogTextAlignment.Left;

    public List<BlogTextRun> Runs { get; set; } = new();
}

public sealed class BlogSource
{
    public string Title { get; set; } = "";
    public string? Author { get; set; }
    public string? Publication { get; set; }
    public int? Year { get; set; }
    public string? Url { get; set; }
}

public sealed class BlogTable
{
    public List<string> Headers { get; set; } = new();
    public List<List<string>> Rows { get; set; } = new();
    public string? Caption { get; set; }
}

// Stored as validated JSON, never executable markup.
public sealed class BlogBlockContent
{
    public int Version { get; set; } = BlogRules.ContentVersion;

    public string? Heading { get; set; }
    public int HeadingLevel { get; set; } = 2;

    public List<BlogParagraph> Paragraphs { get; set; } = new();

    public BlogImagePosition ImagePosition { get; set; } =
        BlogImagePosition.Right;

    public BlogColumnRatio ColumnRatio { get; set; } =
        BlogColumnRatio.Equal;

    public BlogImageWidth ImageWidth { get; set; } =
        BlogImageWidth.Full;

    public BlogTextAlignment Alignment { get; set; } =
        BlogTextAlignment.Left;

    public BlogTable? Table { get; set; }
    public List<BlogSource> Sources { get; set; } = new();
}

public sealed class BlogImageRequest
{
    public Guid SourceImageId { get; set; }

    public BlogImageFormat Format { get; set; } =
        BlogImageFormat.Landscape;

    public string ImageAlt { get; set; } = "";
    public string? Caption { get; set; }
    public ImageCrop Crop { get; set; } = ImageCrop.Default;
}

public sealed class AdminBlogBlockRequest
{
    public BlogBlockType Type { get; set; }

    public BlogBlockContent Content { get; set; } = new();

    public int? RecipeId { get; set; }
    public int? ReferencedArticleId { get; set; }

    public List<BlogImageRequest> Images { get; set; } = new();
}

public sealed class AdminBlogDraftRequest
{
    // Required when updating an existing draft.
    // Generated and checked exclusively by the server.
    public string? Version { get; set; }

    public string Title { get; set; } = "";
    public string ShortDescription { get; set; } = "";
    public int? CategoryId { get; set; }
    public string? SeoTitle { get; set; }
    public string? SeoDescription { get; set; }

    public BlogImageRequest? CoverImage { get; set; }

    // Collection order determines display order.
    public List<AdminBlogBlockRequest> Blocks { get; set; } = new();
}

public sealed record AdminBlogSaveResponse(
    int Id,
    string Slug,
    string Version,
    DateTime UpdatedAt);

public sealed record AdminBlogPublishRequest(string Version);

public sealed record AdminBlogFeatureRequest(bool IsFeatured);

public sealed record AdminBlogCategoryRequest(string? Name);

public sealed record AdminBlogCategoryResponse(
    int Id,
    string Name,
    string Slug,
    int SortOrder,
    int ArticleCount,
    int PublishedArticleCount);

public sealed record AdminBlogArticleSummary(
    int Id,
    string Slug,
    string Title,
    bool IsPublished,
    bool HasDraft,
    bool IsFeatured,
    DateTime UpdatedAt,
    DateTime? PublishedAt);

public sealed record AdminBlogEditResponse(
    int Id,
    string Slug,
    bool IsPublished,
    bool IsFeatured,
    DateTime? PublishedAt,
    AdminBlogDraftRequest Draft);

public sealed record BlogImageResponse(
    string ImagePath,
    string ImageAlt,
    string? Caption,
    BlogImageFormat Format);

public sealed record BlogCategoryResponse(
    int Id,
    string Name,
    string Slug,
    int SortOrder,
    int ArticleCount);

public sealed record BlogArticleCardResponse(
    int Id,
    string Slug,
    string Title,
    string ShortDescription,
    string? CategoryName,
    string? CategorySlug,
    int ReadingMinutes,
    DateTime PublishedAt,
    DateTime UpdatedAt,
    BlogImageResponse? CoverImage);

public sealed record BlogBlockResponse(
    BlogBlockType Type,
    BlogBlockContent Content,
    IReadOnlyList<BlogImageResponse> Images,
    RecipeReferenceResponse? Reference);

public sealed record BlogArticleDetailResponse(
    BlogArticleCardResponse Article,
    string? SeoTitle,
    string? SeoDescription,
    IReadOnlyList<BlogBlockResponse> Blocks);

public sealed record BlogArticleListResponse(
    IReadOnlyList<BlogArticleCardResponse> Items,
    BlogArticleCardResponse? Featured,
    IReadOnlyList<BlogCategoryResponse> Categories,
    int TotalCount,
    int Page,
    int PageSize,
    int TotalPages);

public sealed record AdminBlogReferenceOption(
    int Id,
    string Slug,
    string Title,
    int ReadingMinutes,
    string? ImagePath,
    bool IsPublished);
