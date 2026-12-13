using EmmaLykkeMadBlog.Infrastructure.Models;
using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Services;

public sealed class BlogPublicationMediaService(
    IImageProcessor processor,
    IMediaStorage media,
    ILogger<BlogPublicationMediaService> logger)
    : IBlogPublicationMediaService
{
    private static readonly SemaphoreSlim GenerationGate =
        new(1, 1);

    // Reuse is limited to identical rendered placements.
    // Changes to alt text, captions or block position do
    // not require generating another photograph.
    private readonly record struct RenderKey(
        Guid SourceImageId,
        BlogImageFormat Format,
        double CenterX,
        double CenterY,
        double Zoom);

    private static RenderKey GetKey(BlogImage image) =>
        new(
            image.SourceImageId,
            image.Format,
            image.CropCenterX,
            image.CropCenterY,
            image.CropZoom);

    public async Task PrepareAsync(
        BlogArticleRevision target,
        BlogArticleRevision? previousPublished,
        ICollection<string> createdPaths,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(createdPaths);

        if (target.Images.Count == 0)
            return;

        if (target.Images.Count > BlogRules.MaxImages)
        {
            throw new BlogPublicationMediaException(
                "invalid");
        }

        if (!await GenerationGate.WaitAsync(0, ct))
        {
            throw new BlogPublicationMediaException(
                "media_busy");
        }

        try
        {
            await PrepareCoreAsync(
                target,
                previousPublished,
                createdPaths,
                ct);
        }
        catch (Exception ex) when (
            ex is IOException or
            UnauthorizedAccessException)
        {
            logger.LogWarning(
                "Blog image preparation failed: {ErrorType}",
                ex.GetType().Name);

            throw new BlogPublicationMediaException(
                "media_unavailable");
        }
        finally
        {
            GenerationGate.Release();
        }
    }

    private async Task PrepareCoreAsync(
        BlogArticleRevision target,
        BlogArticleRevision? previousPublished,
        ICollection<string> createdPaths,
        CancellationToken ct)
    {
        var reusable =
            new Dictionary<RenderKey, string>();

        if (previousPublished is not null)
        {
            if (previousPublished.ArticleId !=
                target.ArticleId ||
                previousPublished.State !=
                    BlogRevisionState.Published)
            {
                throw new InvalidOperationException(
                    "Invalid previous blog publication.");
            }

            foreach (var image in
                previousPublished.Images)
            {
                if (string.IsNullOrWhiteSpace(
                        image.ImagePath))
                {
                    continue;
                }

                if (!media.BlogRenderedImageExists(
                        image.ImagePath))
                {
                    continue;
                }

                reusable.TryAdd(
                    GetKey(image),
                    image.ImagePath);
            }
        }

        // Generate sequentially to bound image
        // processing memory usage.
        foreach (var image in target.Images)
        {
            ct.ThrowIfCancellationRequested();

            if (image.SourceImageId == Guid.Empty ||
                !Enum.IsDefined(image.Format))
            {
                throw new BlogPublicationMediaException(
                    "invalid_image");
            }

            var crop = new ImageCrop(
                image.CropCenterX,
                image.CropCenterY,
                image.CropZoom);

            if (!crop.IsValid())
            {
                throw new BlogPublicationMediaException(
                    "invalid_crop");
            }

            var key = GetKey(image);

            if (reusable.TryGetValue(
                    key,
                    out var existingPath))
            {
                image.ImagePath = existingPath;

                continue;
            }

            var original =
                await media.ReadSourceImageAsync(
                    image.SourceImageId,
                    ct);

            if (original is null)
            {
                throw new BlogPublicationMediaException(
                    "source_unavailable");
            }

            var processed =
                await processor.ProcessCropAsync(
                    original,
                    crop,
                    BlogImageSpec.ToCropFormat(
                        image.Format),
                    includeThumbnail: true,
                    ct: ct);

            if (!processed.Succeeded ||
                processed.Main is null ||
                processed.Thumb is null)
            {
                throw new BlogPublicationMediaException(
                    "media_unavailable");
            }

            var path =
                await media.SaveBlogRenderedImageAsync(
                    processed.Main,
                    processed.Thumb,
                    ct);

            // Record newly written files separately
            // from reused files. The transaction owner
            // decides when cleanup is safe.
            createdPaths.Add(path);

            image.ImagePath = path;

            reusable.Add(key, path);
        }
    }
}
