using EmmaLykkeMadBlog.Infrastructure;
using EmmaLykkeMadBlog.Infrastructure.Models;
using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;
using Microsoft.EntityFrameworkCore;

namespace EmmaLykkeMadBlog.Services;

/// <summary>
/// Registers and retrieves privately retained blog
/// photographs. Public image generation is handled
/// separately during article publication.
/// </summary>
public sealed class AdminBlogImageService(
    EmmaLykkeMadDbContext db,
    IImageProcessor processor,
    IMediaStorage media,
    TimeProvider clock,
    ILogger<AdminBlogImageService> logger)
    : IAdminBlogImageService
{
    // Reject overlapping large blog image operations
    // instead of allowing an unbounded memory queue.
    private static readonly SemaphoreSlim MediaGate =
        new(1, 1);

    public async Task<AdminBlogImageUploadResult> UploadAsync(
        Guid adminId,
        Stream body,
        long? contentLength,
        CancellationToken ct)
    {
        if (adminId == Guid.Empty)
        {
            return new("denied");
        }

        if (contentLength is <= 0)
        {
            return new("invalid_image");
        }

        if (contentLength >
            ImageCropSpec.MaxUploadBytes)
        {
            return new("too_large");
        }

        if (!await MediaGate.WaitAsync(0, ct))
        {
            return new("media_busy");
        }

        Guid? sourceId = null;

        // Once persistence has been attempted, its
        // outcome may be uncertain if the connection
        // fails during commit. Retain the source file
        // rather than risk deleting referenced data.
        var persistenceAttempted = false;

        try
        {
            var bytes = await ReadLimitedAsync(
                body,
                ImageCropSpec.MaxUploadBytes,
                ct);

            if (bytes is null)
            {
                return new("too_large");
            }

            if (bytes.Length == 0)
            {
                return new("invalid_image");
            }

            var processed =
                await processor.ProcessSourceAsync(
                    bytes,
                    ct);

            if (!processed.Succeeded ||
                processed.Image is null)
            {
                return new(
                    processed.ErrorCode ??
                    "invalid_image");
            }

            if (!ImageCropSpec.ValidSourceDimensions(
                    processed.Width,
                    processed.Height) ||
                processed.Image.LongLength >
                    ImageCropSpec.MaxStoredSourceBytes)
            {
                return new("image_too_large");
            }

            sourceId = await media.SaveSourceImageAsync(
                processed.Image,
                ct);

            var source = new BlogImageSource
            {
                Id = sourceId.Value,
                Width = processed.Width,
                Height = processed.Height,
                CreatedAt = clock.GetUtcNow().UtcDateTime
            };

            db.BlogImageSource.Add(source);

            ct.ThrowIfCancellationRequested();

            persistenceAttempted = true;

            await db.SaveChangesAsync(ct);

            logger.LogInformation(
                "Admin {AdminId} registered blog image source {SourceId}",
                adminId,
                source.Id);

            return new(
                "ok",
                new AdminBlogImageSourceResponse(
                    source.Id,
                    source.Width,
                    source.Height,
                    source.CreatedAt));
        }
        catch (OperationCanceledException)
            when (ct.IsCancellationRequested)
        {
            CleanupUncommittedSource(
                sourceId,
                persistenceAttempted);

            throw;
        }
        catch (Exception ex) when (
            ex is IOException or
            UnauthorizedAccessException or
            DbUpdateException or
            Npgsql.NpgsqlException)
        {
            CleanupUncommittedSource(
                sourceId,
                persistenceAttempted);

            logger.LogWarning(
                "Blog image upload failed: {ErrorType}; persistence attempted: {PersistenceAttempted}",
                ex.GetType().Name,
                persistenceAttempted);

            return new("unavailable");
        }
        finally
        {
            MediaGate.Release();
        }
    }

    public async Task<AdminBlogImageLibraryResponse>
        GetLibraryAsync(
            int page,
            int pageSize,
            CancellationToken ct)
    {
        page = Math.Clamp(
            page,
            1,
            BlogImageLibraryRules.MaxPage);

        pageSize = Math.Clamp(
            pageSize,
            1,
            BlogImageLibraryRules.MaxPageSize);

        var query =
            db.BlogImageSource.AsNoTracking();

        var count = await query.CountAsync(ct);

        var totalPages = count == 0
            ? 0
            : (int)Math.Ceiling(
                count / (double)pageSize);

        var items = await query
            .OrderByDescending(s => s.CreatedAt)
            .ThenBy(s => s.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(s =>
                new AdminBlogImageSourceResponse(
                    s.Id,
                    s.Width,
                    s.Height,
                    s.CreatedAt))
            .ToListAsync(ct);

        return new AdminBlogImageLibraryResponse(
            items,
            count,
            page,
            pageSize,
            totalPages);
    }

    public async Task<AdminBlogImageReadResult>
        GetSourceAsync(
            Guid sourceId,
            CancellationToken ct)
    {
        if (sourceId == Guid.Empty)
        {
            return new("not_found");
        }

        if (!await MediaGate.WaitAsync(0, ct))
        {
            return new("media_busy");
        }

        try
        {
            // Possessing a private source identifier
            // does not grant access through this service.
            // It must belong to the blog source registry.
            var exists = await db.BlogImageSource
                .AsNoTracking()
                .AnyAsync(
                    s => s.Id == sourceId,
                    ct);

            if (!exists)
            {
                return new("not_found");
            }

            var image =
                await media.ReadSourceImageAsync(
                    sourceId,
                    ct);

            if (image is not { Length: > 0 })
            {
                return new("source_unavailable");
            }

            if (image.LongLength >
                ImageCropSpec.MaxStoredSourceBytes)
            {
                return new("source_unavailable");
            }

            return new("ok", image);
        }
        catch (Exception ex) when (
            ex is IOException or
            UnauthorizedAccessException or
            Npgsql.NpgsqlException)
        {
            logger.LogWarning(
                "Blog source retrieval failed: {ErrorType}",
                ex.GetType().Name);

            return new("unavailable");
        }
        finally
        {
            MediaGate.Release();
        }
    }

    public async Task<AdminBlogImageReadResult>
        GetCropPreviewAsync(
            Guid sourceId,
            BlogImageFormat format,
            ImageCrop crop,
            CancellationToken ct)
    {
        if (sourceId == Guid.Empty)
        {
            return new("not_found");
        }

        if (!Enum.IsDefined(format) ||
            crop is null ||
            !crop.IsValid())
        {
            return new("invalid_crop");
        }

        if (!await MediaGate.WaitAsync(0, ct))
        {
            return new("media_busy");
        }

        try
        {
            var source = await db.BlogImageSource
                .AsNoTracking()
                .Where(s => s.Id == sourceId)
                .Select(s => new
                {
                    s.Width,
                    s.Height
                })
                .SingleOrDefaultAsync(ct);

            if (source is null)
            {
                return new("not_found");
            }

            var dimensions = ImageCropSpec.GetDimensions(
                BlogImageSpec.ToCropFormat(format));

            if (!crop.FitsSource(
                    source.Width,
                    source.Height,
                    dimensions.Width,
                    dimensions.Height))
            {
                return new("invalid_crop");
            }

            var bytes =
                await media.ReadSourceImageAsync(
                    sourceId,
                    ct);

            if (bytes is not { Length: > 0 })
            {
                return new("source_unavailable");
            }

            var result =
                await processor.ProcessCropAsync(
                    bytes,
                    crop,
                    BlogImageSpec.ToCropFormat(format),
                    includeThumbnail: true,
                    ct: ct);

            if (!result.Succeeded ||
                result.Thumb is not { Length: > 0 })
            {
                return new(
                    result.ErrorCode ??
                    "invalid_image");
            }

            // The preview is returned directly to the
            // authorized caller. No public media file
            // or database placement is created.
            return new("ok", result.Thumb);
        }
        catch (Exception ex) when (
            ex is IOException or
            UnauthorizedAccessException or
            Npgsql.NpgsqlException)
        {
            logger.LogWarning(
                "Blog crop preview failed: {ErrorType}",
                ex.GetType().Name);

            return new("unavailable");
        }
        finally
        {
            MediaGate.Release();
        }
    }

    private void CleanupUncommittedSource(
        Guid? sourceId,
        bool persistenceAttempted)
    {
        if (sourceId is null)
        {
            return;
        }

        if (persistenceAttempted)
        {
            // A later reconciliation process can
            // identify files with no database row.
            // Never delete after an uncertain commit.
            logger.LogWarning(
                "Retaining blog image source {SourceId} for reconciliation",
                sourceId.Value);

            return;
        }

        media.DeleteSourceImage(sourceId.Value);
    }

    private static async Task<byte[]?> ReadLimitedAsync(
        Stream body,
        int maximum,
        CancellationToken ct)
    {
        using var buffer = new MemoryStream();

        var chunk = new byte[81920];

        while (true)
        {
            var read = await body.ReadAsync(
                chunk.AsMemory(),
                ct);

            if (read == 0)
            {
                return buffer.ToArray();
            }

            if (buffer.Length + read > maximum)
            {
                return null;
            }

            buffer.Write(chunk, 0, read);
        }
    }
}
