using System.Text.Json;
using EmmaLykkeMadBlog.DTOs;

using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;
using Microsoft.Extensions.Options;

namespace EmmaLykkeMadBlog.Infrastructure.Media;

// Writes and deletes recipe images under the media root. Only files of exactly our own shape are ever touched:
// recipes/<year>/<month>/<32 random hex characters>.webp (and the -640 copy). Nothing here can be executed.
public class FileMediaStorage : IMediaStorage
{
    private static readonly Regex MainPathShape =
        new(@"^recipes/\d{4}/\d{2}/[0-9a-f]{32}\.webp$", RegexOptions.Compiled);

    private readonly string root;
    private readonly string privateRoot;
    private readonly ILogger<FileMediaStorage> logger;

    public FileMediaStorage(IOptions<MediaOptions> options, ILogger<FileMediaStorage> logger)
    {
        this.logger = logger;

        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(options.Value.RootPath));
        Directory.CreateDirectory(root); // fails loudly at startup if the drive or folder is wrong

        // Default to a sibling directory, not a child
        // of the publicly served media root.
        var parent = Path.GetDirectoryName(root)
            ?? throw new InvalidOperationException(
                "The media root must have a parent directory.");

        var configuredPrivateRoot = options.Value.PrivateRootPath;

        privateRoot = Path.TrimEndingDirectorySeparator(
            Path.GetFullPath(
                string.IsNullOrWhiteSpace(configuredPrivateRoot)
                    ? Path.Combine(parent,
                        Path.GetFileName(root) + "-private")
                    : configuredPrivateRoot));

        if (PathsOverlap(root, privateRoot))
            throw new InvalidOperationException(
                "Public and private media directories must not overlap.");

        EnsureNoReparsePoints(root);
        EnsureNoReparsePoints(privateRoot);

        Directory.CreateDirectory(privateRoot);

        EnsureNoReparsePoints(privateRoot);
    }

    // Source images use an independent identifier so
    // recropping does not change the retained original.
    public async Task<Guid> SaveSourceImageAsync(
        byte[] image, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(image);

        if (image.Length == 0)
            throw new ArgumentException(
                "Source image is empty.", nameof(image));

        var sourceId = Guid.NewGuid();
        var destination = SourcePath(sourceId);

        var temporary = Path.Combine(
            privateRoot,
            Guid.NewGuid().ToString("N") + ".tmp");

        try
        {
            await WriteNewAsync(temporary, image, ct);

            ct.ThrowIfCancellationRequested();

            // Never replace an existing source image.
            File.Move(temporary, destination);

            return sourceId;
        }
        finally
        {
            DeleteQuietly(temporary);
        }
    }

    public async Task<byte[]?> ReadSourceImageAsync(
        Guid sourceId, CancellationToken ct)
    {
        var path = SourcePath(sourceId);

        try
        {
            await using var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read);

            // Separate upper bound for internally encoded
            // source images, not the browser upload limit.
            const long maxStoredSourceBytes =
                ImageCropSpec.MaxStoredSourceBytes;

            if (stream.Length <= 0 ||
                stream.Length > maxStoredSourceBytes)
            {
                throw new InvalidDataException(
                    "Invalid stored source image size.");
            }

            var bytes = new byte[(int)stream.Length];

            await stream.ReadExactlyAsync(
                bytes.AsMemory(), ct);

            return bytes;
        }
        catch (FileNotFoundException)
        {
            return null;
        }
    }

    public void DeleteSourceImage(Guid sourceId)
    {
        if (sourceId == Guid.Empty)
        {
            logger.LogWarning(
                "Refused to delete an invalid source image identifier");

            return;
        }

        try
        {
            DeleteQuietly(SourcePath(sourceId));
        }
        catch (Exception ex) when (
            ex is IOException or
            UnauthorizedAccessException or
            InvalidOperationException)
        {
            // Path validation remains mandatory.
            // A cleanup failure must not undo the
            // result of an already committed operation.
            logger.LogWarning(
                "Could not safely delete a private source image: {Error}",
                ex.GetType().Name);
        }
    }

    private string SourcePath(Guid sourceId)
    {
        if (sourceId == Guid.Empty)
            throw new ArgumentException(
                "Invalid source image identifier.",
                nameof(sourceId));

        EnsureNoReparsePoints(privateRoot);

        var path = Path.Combine(
            privateRoot,
            sourceId.ToString("N") + ".webp");

        EnsureNoReparsePoints(path);

        return path;
    }

    private static bool PathsOverlap(
        string first, string second)
    {
        var comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

        static string WithSeparator(string path) =>
            Path.EndsInDirectorySeparator(path)
                ? path
                : path + Path.DirectorySeparatorChar;

        return string.Equals(first, second, comparison) ||
            WithSeparator(first).StartsWith(
                WithSeparator(second), comparison) ||
            WithSeparator(second).StartsWith(
                WithSeparator(first), comparison);
    }

    // Reject symbolic links and Windows junctions in
    // storage paths to avoid accidental directory aliases.
    private static void EnsureNoReparsePoints(string path)
    {
        string? current = Path.GetFullPath(path);

        while (!string.IsNullOrEmpty(current))
        {
            try
            {
                var attributes = File.GetAttributes(current);

                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidOperationException(
                        "Media storage cannot use symbolic links or junctions.");
            }
            catch (FileNotFoundException)
            {
                // A new source file need not exist yet.
            }
            catch (DirectoryNotFoundException)
            {
                // A new storage directory need not exist yet.
            }

            current = Path.GetDirectoryName(current);
        }
    }

    public async Task<string> SaveRecipeImageAsync(byte[] main, byte[] thumb, DateTime utcNow, CancellationToken ct)
    {
        var name = RandomNumberGenerator.GetHexString(32, lowercase: true);
        var relative = string.Create(CultureInfo.InvariantCulture, $"recipes/{utcNow:yyyy}/{utcNow:MM}/{name}.webp");

        var mainFile = FullPath(relative);
        var thumbFile = FullPath(RecipeImageSpec.ThumbPath(relative));

        Directory.CreateDirectory(Path.GetDirectoryName(mainFile)!);

        try
        {
            await WriteNewAsync(mainFile, main, ct);
            await WriteNewAsync(thumbFile, thumb, ct);
        }
        catch
        {
            DeleteQuietly(mainFile);
            DeleteQuietly(thumbFile);
            throw;
        }

        return relative;
    }

    private const int MaxPortraitMetadataBytes =
        16 * 1024;

    private static readonly JsonSerializerOptions
        PortraitJsonOptions =
            new(JsonSerializerDefaults.Web);

    private readonly SemaphoreSlim portraitGate =
        new(1, 1);

    private string PortraitMetadataPath()
    {
        EnsureNoReparsePoints(privateRoot);

        var path = Path.Combine(
            privateRoot,
            "owner-portrait.json");

        EnsureNoReparsePoints(path);

        return path;
    }

    private string PublishedPortraitPath()
    {
        var path = FullPath(
            OwnerPortraitSpec.RelativePath);

        EnsureNoReparsePoints(path);

        return path;
    }

    private async Task<OwnerPortraitMetadataEnvelope?>
        ReadPortraitEnvelopeAsync(
            CancellationToken ct)
    {
        var path = PortraitMetadataPath();

        try
        {
            await using var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read);

            if (stream.Length <= 0 ||
                stream.Length > MaxPortraitMetadataBytes)
            {
                throw new InvalidDataException(
                    "Invalid portrait metadata size.");
            }

            var bytes = new byte[(int)stream.Length];

            await stream.ReadExactlyAsync(
                bytes.AsMemory(), ct);

            var envelope =
                JsonSerializer.Deserialize<
                    OwnerPortraitMetadataEnvelope>(
                        bytes,
                        PortraitJsonOptions);

            if (envelope is null ||
                envelope.Current is null ||
                !envelope.Current.IsValid() ||
                (envelope.Previous is not null &&
                 !envelope.Previous.IsValid()))
            {
                throw new InvalidDataException(
                    "Invalid portrait metadata.");
            }

            return envelope;
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (Exception ex) when (
            ex is JsonException or InvalidDataException)
        {
            logger.LogWarning(
                "Invalid private portrait metadata: {Error}",
                ex.GetType().Name);

            return null;
        }
    }

    private async Task<OwnerPortraitMetadata?>
        ResolvePortraitMetadataAsync(
            CancellationToken ct)
    {
        var envelope =
            await ReadPortraitEnvelopeAsync(ct);

        if (envelope is null)
            return null;

        var path = PublishedPortraitPath();

        try
        {
            await using var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read);

            if (stream.Length <= 0 ||
                stream.Length >
                    OwnerPortraitSpec.MaxUploadBytes)
            {
                return null;
            }

            var hash = Convert.ToHexString(
                await SHA256.HashDataAsync(
                    stream, ct));

            // Current state normally matches the
            // published image. Previous state allows
            // recovery from interrupted publication.
            foreach (var candidate in new[]
            {
                envelope.Current,
                envelope.Previous
            })
            {
                if (candidate is null)
                    continue;

                if (!string.Equals(
                    hash,
                    candidate.PublishedSha256,
                    StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (!File.Exists(
                    SourcePath(candidate.SourceImageId)))
                {
                    continue;
                }

                return candidate;
            }

            logger.LogWarning(
                "Published portrait does not match retained metadata");

            return null;
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (DirectoryNotFoundException)
        {
            return null;
        }
    }

    public async Task<OwnerPortraitMetadata?>
        ReadOwnerPortraitMetadataAsync(
            CancellationToken ct)
    {
        await portraitGate.WaitAsync(ct);

        try
        {
            return await ResolvePortraitMetadataAsync(ct);
        }
        finally
        {
            portraitGate.Release();
        }
    }

    public async Task<OwnerPortraitMetadata>
        SaveCroppedOwnerPortraitAsync(
            byte[] image,
            Guid sourceImageId,
            ImageCrop crop,
            CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(crop);

        if (image.Length == 0 ||
            image.Length >
                OwnerPortraitSpec.MaxUploadBytes ||
            !crop.IsValid() ||
            sourceImageId == Guid.Empty)
        {
            throw new ArgumentException(
                "Invalid cropped portrait.");
        }

        await portraitGate.WaitAsync(ct);

        try
        {
            if (!File.Exists(
                SourcePath(sourceImageId)))
            {
                throw new FileNotFoundException(
                    "Retained portrait source is missing.");
            }

            // Capture both recovery states before changing
            // the stored portrait metadata.
            var oldEnvelope =
                await ReadPortraitEnvelopeAsync(ct);

            var previous =
                await ResolvePortraitMetadataAsync(ct);

            var metadata = new OwnerPortraitMetadata(
                sourceImageId,
                crop,
                Guid.NewGuid(),
                Convert.ToHexString(
                    SHA256.HashData(image)));

            var envelope =
                new OwnerPortraitMetadataEnvelope(
                    metadata,
                    previous);

            var bytes =
                JsonSerializer.SerializeToUtf8Bytes(
                    envelope,
                    PortraitJsonOptions);

            if (bytes.Length > MaxPortraitMetadataBytes)
            {
                throw new InvalidDataException(
                    "Portrait metadata is too large.");
            }

            var metadataPath = PortraitMetadataPath();

            var temporary = Path.Combine(
                privateRoot,
                Guid.NewGuid().ToString("N") +
                    ".tmp");

            try
            {
                // Commit recovery metadata before
                // publishing the new public image.
                await WriteNewAsync(
                    temporary, bytes, ct);

                ct.ThrowIfCancellationRequested();

                File.Move(
                    temporary,
                    metadataPath,
                    overwrite: true);

                // Reuses existing atomic public image
                // replacement logic.
                await SaveOwnerPortraitAsync(
                    image, ct);

                // Publication succeeded. Complete metadata
                // finalization before removing obsolete sources.
                await FinalizePortraitPublicationAsync(
                    metadata,
                    oldEnvelope);

                return metadata;
            }
            finally
            {
                DeleteQuietly(temporary);
            }
        }
        finally
        {
            portraitGate.Release();
        }
    }

    // Called only while portraitGate is held and the
    // new public photograph has been published successfully.
    private async Task FinalizePortraitPublicationAsync(
        OwnerPortraitMetadata metadata,
        OwnerPortraitMetadataEnvelope? oldEnvelope)
    {
        string? temporary = null;

        try
        {
            // The public image is committed already.
            // Finish metadata finalization independently
            // of browser disconnection.
            using var timeout =
                new CancellationTokenSource(
                    TimeSpan.FromSeconds(15));

            var ct = timeout.Token;

            // Confirm that publication really matches
            // the newly generated metadata.
            var published =
                await ResolvePortraitMetadataAsync(ct);

            if (published is null ||
                published.Revision != metadata.Revision ||
                published.SourceImageId !=
                    metadata.SourceImageId)
            {
                logger.LogWarning(
                    "Portrait cleanup skipped because publication could not be verified");

                return;
            }

            // Remove the previous recovery reference
            // only after successful publication.
            var finalized =
                new OwnerPortraitMetadataEnvelope(
                    metadata,
                    null);

            var bytes =
                JsonSerializer.SerializeToUtf8Bytes(
                    finalized,
                    PortraitJsonOptions);

            if (bytes.Length > MaxPortraitMetadataBytes)
            {
                throw new InvalidDataException(
                    "Portrait metadata is too large.");
            }

            var destination =
                PortraitMetadataPath();

            temporary = Path.Combine(
                privateRoot,
                Guid.NewGuid().ToString("N") +
                    ".tmp");

            await WriteNewAsync(
                temporary,
                bytes,
                ct);

            ct.ThrowIfCancellationRequested();

            File.Move(
                temporary,
                destination,
                overwrite: true);

            // Metadata now references only the current
            // source. Previous sources can be removed.
            var obsolete = new HashSet<Guid>();

            if (oldEnvelope is not null)
            {
                obsolete.Add(
                    oldEnvelope.Current.SourceImageId);

                if (oldEnvelope.Previous is not null)
                {
                    obsolete.Add(
                        oldEnvelope.Previous.SourceImageId);
                }
            }

            // Never remove the source used by the
            // current photograph, including during recrop.
            obsolete.Remove(metadata.SourceImageId);
            obsolete.Remove(Guid.Empty);

            foreach (var sourceId in obsolete)
            {
                DeleteSourceImage(sourceId);
            }
        }
        catch (Exception ex) when (
            ex is IOException or
            UnauthorizedAccessException or
            InvalidOperationException or
            JsonException or
            OperationCanceledException)
        {
            // Keep any obsolete files when finalization
            // cannot be completed. Reconciliation can
            // inspect them later.
            logger.LogWarning(
                "Portrait cleanup could not be completed: {Error}",
                ex.GetType().Name);
        }
        finally
        {
            if (temporary is not null)
                DeleteQuietly(temporary);
        }
    }

    public async Task SaveOwnerPortraitAsync(
        byte[] image, CancellationToken ct)
    {
        var destination = FullPath(
            OwnerPortraitSpec.RelativePath);

        var directory = Path.GetDirectoryName(destination)!;

        Directory.CreateDirectory(directory);

        // Write the complete new image before replacing
        // the currently published portrait.
        var temporary = Path.Combine(
            directory,
            Guid.NewGuid().ToString("N") + ".tmp");

        try
        {
            await WriteNewAsync(temporary, image, ct);

            ct.ThrowIfCancellationRequested();

            File.Move(temporary, destination, overwrite: true);
        }
        finally
        {
            DeleteQuietly(temporary);
        }
    }

    public void DeleteRecipeImage(string relativePath)
    {
        if (!MainPathShape.IsMatch(relativePath))
        {
            logger.LogWarning("Refused to delete an image path of an unexpected shape");
            return;
        }

        try
        {
            var main = FullPath(relativePath);

            var thumb = FullPath(
                RecipeImageSpec.ThumbPath(relativePath));

            EnsureNoReparsePoints(main);
            EnsureNoReparsePoints(thumb);

            DeleteQuietly(main);
            DeleteQuietly(thumb);
        }
        catch (Exception ex) when (
            ex is IOException or
            UnauthorizedAccessException or
            InvalidOperationException)
        {
            logger.LogWarning(
                "Could not safely delete recipe images: {Error}",
                ex.GetType().Name);
        }
    }

    // CreateNew: an existing file is never overwritten.
    private static async Task WriteNewAsync(string path, byte[] bytes, CancellationToken ct)
    {
        await using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        await stream.WriteAsync(bytes, ct);
    }

    private string FullPath(string relative)
    {
        var full = Path.GetFullPath(Path.Combine(root, relative));

        if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Path is outside the media root.");

        return full;
    }

    private void DeleteQuietly(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning("Could not delete an image file: {Error}", ex.GetType().Name);
        }
    }


    // ---------- Generated blog photographs ----------

    private static readonly Regex BlogRenderedPathShape =
        new(
            @"\Ablog-rendered/[0-9a-f]{32}\.webp\z",
            RegexOptions.Compiled |
            RegexOptions.CultureInvariant);

    private const int MaxBlogMainBytes =
        20 * 1024 * 1024;

    private const int MaxBlogThumbnailBytes =
        4 * 1024 * 1024;

    private string BlogRenderedDirectory()
    {
        EnsureNoReparsePoints(privateRoot);

        var directory = Path.Combine(
            privateRoot,
            "blog-rendered");

        Directory.CreateDirectory(directory);

        EnsureNoReparsePoints(directory);

        return directory;
    }

    private string BlogRenderedFilePath(
        string relativePath,
        bool thumbnail)
    {
        if (string.IsNullOrWhiteSpace(relativePath) ||
            !BlogRenderedPathShape.IsMatch(relativePath))
        {
            throw new ArgumentException(
                "Invalid generated blog image path.",
                nameof(relativePath));
        }

        // The allowlisted path consists exclusively
        // of a fixed directory and a random identifier.
        var filename = relativePath[
            "blog-rendered/".Length..];

        if (thumbnail)
        {
            filename =
                filename[..^5] + "-640.webp";
        }

        var path = Path.Combine(
            BlogRenderedDirectory(),
            filename);

        EnsureNoReparsePoints(path);

        return path;
    }

    private static bool ValidBlogWebp(
        byte[]? bytes,
        int maximumBytes)
    {
        if (bytes is null ||
            bytes.Length < 12 ||
            bytes.Length > maximumBytes)
        {
            return false;
        }

        if (bytes[0] != (byte)'R' ||
            bytes[1] != (byte)'I' ||
            bytes[2] != (byte)'F' ||
            bytes[3] != (byte)'F' ||
            bytes[8] != (byte)'W' ||
            bytes[9] != (byte)'E' ||
            bytes[10] != (byte)'B' ||
            bytes[11] != (byte)'P')
        {
            return false;
        }

        var declaredLength =
            (long)System.Buffers.Binary.BinaryPrimitives
                .ReadUInt32LittleEndian(
                    bytes.AsSpan(4, 4)) + 8;

        return declaredLength == bytes.LongLength;
    }

    public async Task<string>
        SaveBlogRenderedImageAsync(
            byte[] main,
            byte[] thumbnail,
            CancellationToken ct)
    {
        if (!ValidBlogWebp(
                main,
                MaxBlogMainBytes) ||
            !ValidBlogWebp(
                thumbnail,
                MaxBlogThumbnailBytes))
        {
            throw new InvalidDataException(
                "Invalid generated blog photograph.");
        }

        var relativePath =
            "blog-rendered/" +
            Guid.NewGuid().ToString("N") +
            ".webp";

        var mainPath = BlogRenderedFilePath(
            relativePath,
            thumbnail: false);

        var thumbPath = BlogRenderedFilePath(
            relativePath,
            thumbnail: true);

        var directory =
            BlogRenderedDirectory();

        var mainTemporary = Path.Combine(
            directory,
            Guid.NewGuid().ToString("N") + ".tmp");

        var thumbTemporary = Path.Combine(
            directory,
            Guid.NewGuid().ToString("N") + ".tmp");

        var mainMoved = false;
        var thumbMoved = false;
        var completed = false;

        try
        {
            // Complete both files before placing them
            // under their final immutable names.
            await WriteNewAsync(
                mainTemporary,
                main,
                ct);

            await WriteNewAsync(
                thumbTemporary,
                thumbnail,
                ct);

            ct.ThrowIfCancellationRequested();

            EnsureNoReparsePoints(directory);

            // Never overwrite an existing photograph.
            File.Move(
                mainTemporary,
                mainPath);

            mainMoved = true;

            File.Move(
                thumbTemporary,
                thumbPath);

            thumbMoved = true;

            ct.ThrowIfCancellationRequested();

            completed = true;

            return relativePath;
        }
        finally
        {
            DeleteQuietly(mainTemporary);
            DeleteQuietly(thumbTemporary);

            // No database registration has occurred at
            // this layer. Incomplete pairs can safely
            // be removed.
            if (!completed)
            {
                if (mainMoved)
                    DeleteQuietly(mainPath);

                if (thumbMoved)
                    DeleteQuietly(thumbPath);
            }
        }
    }

    public async Task<byte[]?>
        ReadBlogRenderedImageAsync(
            string relativePath,
            bool thumbnail,
            CancellationToken ct)
    {
        var path = BlogRenderedFilePath(
            relativePath,
            thumbnail);

        var maximum = thumbnail
            ? MaxBlogThumbnailBytes
            : MaxBlogMainBytes;

        try
        {
            await using var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                81920,
                FileOptions.Asynchronous |
                FileOptions.SequentialScan);

            if (stream.Length < 12 ||
                stream.Length > maximum)
            {
                return null;
            }

            var bytes = new byte[
                checked((int)stream.Length)];

            await stream.ReadExactlyAsync(
                bytes.AsMemory(),
                ct);

            return ValidBlogWebp(bytes, maximum)
                ? bytes
                : null;
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (DirectoryNotFoundException)
        {
            return null;
        }
    }

    public bool BlogRenderedImageExists(
        string relativePath)
    {
        var mainPath = BlogRenderedFilePath(
            relativePath,
            thumbnail: false);

        var thumbPath = BlogRenderedFilePath(
            relativePath,
            thumbnail: true);

        return File.Exists(mainPath) &&
               File.Exists(thumbPath);
    }

    public void DeleteBlogRenderedImage(
        string relativePath)
    {
        // Validate both paths before removing either
        // file. Existing recipe and source-image paths
        // are never accepted here.
        try
        {
            var mainPath = BlogRenderedFilePath(
                relativePath,
                thumbnail: false);

            var thumbPath = BlogRenderedFilePath(
                relativePath,
                thumbnail: true);

            DeleteQuietly(mainPath);
            DeleteQuietly(thumbPath);
        }
        catch (Exception ex) when (
            ex is ArgumentException or
            IOException or
            UnauthorizedAccessException or
            InvalidOperationException)
        {
            logger.LogWarning(
                "Could not safely remove generated blog media: {ErrorType}",
                ex.GetType().Name);
        }
    }


    private static readonly Regex BlogCleanupFileShape =
        new(
            @"\A([0-9a-f]{32})(?:-640)?\.webp\z",
            RegexOptions.Compiled |
            RegexOptions.CultureInvariant);

    private static readonly Regex BlogTemporaryFileShape =
        new(
            @"\A[0-9a-f]{32}\.tmp\z",
            RegexOptions.Compiled |
            RegexOptions.CultureInvariant);

    public int ReconcileBlogRenderedImages(
        IReadOnlySet<string> referencedPaths,
        DateTime olderThanUtc,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(referencedPaths);

        if (olderThanUtc.Kind != DateTimeKind.Utc ||
            olderThanUtc > DateTime.UtcNow.AddHours(-24))
        {
            throw new ArgumentException(
                "Invalid blog media cleanup cutoff.",
                nameof(olderThanUtc));
        }

        var directory = BlogRenderedDirectory();

        EnsureNoReparsePoints(directory);

        // Bound filesystem work per cleanup invocation.
        const int maximumDeletes = 200;

        var deleted = 0;

        foreach (var file in Directory.EnumerateFiles(
            directory,
            "*",
            SearchOption.TopDirectoryOnly))
        {
            ct.ThrowIfCancellationRequested();

            if (deleted >= maximumDeletes)
                break;

            var filename = Path.GetFileName(file);

            var renderedMatch =
                BlogCleanupFileShape.Match(filename);

            var temporary =
                BlogTemporaryFileShape.IsMatch(filename);

            // Never remove unknown file types or
            // filenames outside our exact namespace.
            if (!renderedMatch.Success && !temporary)
                continue;

            try
            {
                EnsureNoReparsePoints(file);

                var information = new FileInfo(file);

                if (!information.Exists ||
                    information.LastWriteTimeUtc >= olderThanUtc ||
                    information.CreationTimeUtc >= olderThanUtc)
                {
                    continue;
                }

                if (renderedMatch.Success)
                {
                    var relativePath =
                        "blog-rendered/" +
                        renderedMatch.Groups[1].Value +
                        ".webp";

                    // Both image variants share one
                    // database reference.
                    if (referencedPaths.Contains(relativePath))
                        continue;
                }

                // Delete only this validated file.
                // A missing file is harmless.
                File.Delete(file);

                deleted++;
            }
            catch (Exception ex) when (
                ex is IOException or
                UnauthorizedAccessException or
                InvalidOperationException)
            {
                logger.LogWarning(
                    "Generated blog image cleanup skipped a file: {ErrorType}",
                    ex.GetType().Name);
            }
        }

        return deleted;
    }
}
