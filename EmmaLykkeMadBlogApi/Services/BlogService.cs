using System.Text.Json;
using EmmaLykkeMadBlog.Infrastructure.Models;
using EmmaLykkeMadBlog.Repositories.Interfaces;
using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Services;

public sealed class BlogService(
    IBlogRepository repository,
    ILogger<BlogService> logger)
    : IBlogService
{
    private const int MaxPage = 10000;
    private const int MaxPageSize = 24;
    private const int MaxSearchLength = 200;

    private static readonly JsonSerializerOptions BlogJson =
        new(JsonSerializerDefaults.Web);

    // ---------- Public article overview ----------

    public async Task<BlogArticleListResponse>
        GetArticlesAsync(
            string? categorySlug,
            string? search,
            int page,
            int pageSize,
            CancellationToken ct)
    {
        page = Math.Clamp(page, 1, MaxPage);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);

        categorySlug = NormalizeFilter(
            categorySlug,
            BlogRules.MaxCategoryNameLength);

        search = NormalizeFilter(
            search,
            MaxSearchLength);

        var total =
            await repository.CountPublishedArticlesAsync(
                categorySlug,
                search,
                ct);

        var totalPages = (int)Math.Ceiling(
            total / (double)pageSize);

        page = Math.Min(
            page,
            Math.Max(1, totalPages));

        var items =
            await repository.GetPublishedArticlesAsync(
                categorySlug,
                search,
                (page - 1) * pageSize,
                pageSize,
                ct);

        var categories =
            await repository.GetPublicCategoriesAsync(ct);

        BlogArticleCardResponse? featured = null;

        // Show the featured article only on the main,
        // unfiltered first page of the blog.
        if (page == 1 &&
            categorySlug is null &&
            search is null)
        {
            featured =
                await repository.GetFeaturedArticleAsync(ct);
        }

        return new BlogArticleListResponse(
            items,
            featured,
            categories,
            total,
            page,
            pageSize,
            totalPages);
    }

    public Task<IReadOnlyList<BlogCategoryResponse>>
        GetCategoriesAsync(CancellationToken ct) =>
        repository.GetPublicCategoriesAsync(ct);

    // ---------- Individual published article ----------

    public async Task<BlogArticleDetailResponse?>
        GetDetailAsync(
            string slug,
            CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(slug) ||
            slug.Length > BlogRules.MaxTitleLength ||
            slug.Any(char.IsControl))
        {
            return null;
        }

        var revision =
            await repository.GetPublishedRevisionAsync(
                slug,
                ct);

        if (revision is null ||
            revision.State != BlogRevisionState.Published ||
            revision.Article.PublishedAt is null)
        {
            return null;
        }

        var article = revision.Article;

        var cover = revision.Images.SingleOrDefault(
            i => i.BlockId == null);

        var publicCover =
            cover is null
                ? null
                : MapPublicImage(cover);

        var card = new BlogArticleCardResponse(
            article.Id,
            article.Slug,
            revision.Title,
            revision.ShortDescription,
            revision.Category?.Name,
            revision.Category?.Slug,
            revision.ReadingMinutes,
            article.PublishedAt.Value,
            revision.UpdatedAt,
            publicCover);

        // Fetch all referenced targets in at most
        // two queries, independently of block count.

        var recipeIds = revision.Blocks
            .Where(b =>
                b.BlockType == BlogBlockType.Recipe &&
                b.RecipeId.HasValue)
            .Select(b => b.RecipeId!.Value)
            .Distinct()
            .ToArray();

        var articleIds = revision.Blocks
            .Where(b =>
                b.BlockType == BlogBlockType.Article &&
                b.ReferencedArticleId.HasValue &&
                b.ReferencedArticleId.Value != article.Id)
            .Select(b => b.ReferencedArticleId!.Value)
            .Distinct()
            .ToArray();

        var recipes =
            await repository.GetPublicRecipeReferencesAsync(
                recipeIds,
                ct);

        var articles =
            await repository.GetPublicArticleReferencesAsync(
                articleIds,
                ct);

        var blocks = new List<BlogBlockResponse>();

        foreach (var block in revision.Blocks
            .OrderBy(b => b.SortOrder))
        {
            if (!Enum.IsDefined(block.BlockType))
            {
                logger.LogWarning(
                    "Unknown blog block type in block {BlockId}",
                    block.Id);

                continue;
            }

            var content = ReadContent(block);

            if (content is null)
                continue;

            RecipeReferenceResponse? reference = null;

            if (block.BlockType == BlogBlockType.Recipe)
            {
                if (block.RecipeId is not int recipeId ||
                    !recipes.TryGetValue(
                        recipeId, out reference))
                {
                    // Deleted and unpublished recipes
                    // never produce a public reference.
                    continue;
                }
            }

            if (block.BlockType == BlogBlockType.Article)
            {
                if (block.ReferencedArticleId
                        is not int targetId ||
                    !articles.TryGetValue(
                        targetId, out reference))
                {
                    continue;
                }
            }

            if (reference is not null)
            {
                reference = reference with
                {
                    SortOrder = block.SortOrder
                };
            }

            var images = block.Images
                .OrderBy(i => i.SortOrder)
                .Select(MapPublicImage)
                .OfType<BlogImageResponse>()
                .ToArray();

            if (block.BlockType is
                BlogBlockType.Image or
                BlogBlockType.Gallery)
            {
                if (images.Length == 0)
                    continue;
            }

            var publicType = block.BlockType;

            // Preserve readable text if an associated
            // image is unavailable.
            if (publicType == BlogBlockType.TextAndImage &&
                images.Length == 0)
            {
                publicType = BlogBlockType.Text;
            }

            blocks.Add(new BlogBlockResponse(
                publicType,
                content,
                images,
                reference));
        }

        return new BlogArticleDetailResponse(
            card,
            revision.SeoTitle,
            revision.SeoDescription,
            blocks);
    }

    // ---------- Safe public projections ----------

    private BlogBlockContent? ReadContent(
        BlogContentBlock block)
    {
        try
        {
            var content =
                JsonSerializer.Deserialize<BlogBlockContent>(
                    block.ContentJson,
                    BlogJson);

            if (content is null ||
                content.Version != BlogRules.ContentVersion)
            {
                logger.LogWarning(
                    "Unsupported content in blog block {BlockId}",
                    block.Id);

                return null;
            }

            // Defense in depth: validate persisted content
            // before returning it to the public renderer.
            var request = new AdminBlogDraftRequest
            {
                Blocks =
                [
                    new AdminBlogBlockRequest
                    {
                        Type = block.BlockType,
                        Content = content,
                        RecipeId = block.RecipeId,
                        ReferencedArticleId =
                            block.ReferencedArticleId
                    }
                ]
            };

            var errors =
                BlogContentValidator.Validate(request);

            if (errors.Count != 0)
            {
                logger.LogWarning(
                    "Invalid stored content in blog block {BlockId}",
                    block.Id);

                return null;
            }

            return content;
        }
        catch (JsonException)
        {
            logger.LogWarning(
                "Invalid JSON in blog block {BlockId}",
                block.Id);

            return null;
        }
    }

    private static BlogImageResponse? MapPublicImage(
        BlogImage image)
    {
        if (string.IsNullOrWhiteSpace(image.ImagePath) ||
            !Enum.IsDefined(image.Format))
        {
            return null;
        }

        // Deliberately omit the original source ID,
        // private storage location and crop coordinates.
        return new BlogImageResponse(
            image.ImagePath,
            image.ImageAlt,
            image.Caption,
            image.Format);
    }

    private static string? NormalizeFilter(
        string? value,
        int maximum)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        value = value.Trim();

        if (value.Length > maximum ||
            value.Any(char.IsControl))
        {
            throw new ArgumentException(
                "Invalid blog filter.");
        }

        return value;
    }
}
