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
    private readonly ILogger<FileMediaStorage> logger;

    public FileMediaStorage(IOptions<MediaOptions> options, ILogger<FileMediaStorage> logger)
    {
        this.logger = logger;

        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(options.Value.RootPath));
        Directory.CreateDirectory(root); // fails loudly at startup if the drive or folder is wrong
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

        DeleteQuietly(FullPath(relativePath));
        DeleteQuietly(FullPath(RecipeImageSpec.ThumbPath(relativePath)));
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
}