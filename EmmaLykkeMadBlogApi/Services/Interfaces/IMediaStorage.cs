using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Services.Interfaces;

public interface IMediaStorage
{
    // Private, validated and metadata-free source images.
    Task<Guid> SaveSourceImageAsync(
        byte[] image, CancellationToken ct);

    Task<byte[]?> ReadSourceImageAsync(
        Guid sourceId, CancellationToken ct);

    void DeleteSourceImage(Guid sourceId);

    // Writes the main image and its small copy under random names. Returns the main image's relative path.
    Task<string> SaveRecipeImageAsync(byte[] main, byte[] thumb, DateTime utcNow, CancellationToken ct);

    // Deletes both files. Only paths of exactly our own shape are accepted, and a missing file is not an error.
    void DeleteRecipeImage(string relativePath);

    Task SaveOwnerPortraitAsync(
        byte[] image, CancellationToken ct);

    Task<OwnerPortraitMetadata?>
        ReadOwnerPortraitMetadataAsync(
            CancellationToken ct);

    Task<OwnerPortraitMetadata>
        SaveCroppedOwnerPortraitAsync(
            byte[] image,
            Guid sourceImageId,
            ImageCrop crop,
            CancellationToken ct);


    // Generated blog photographs remain outside the
    // static public media directory. Public access must
    // be authorized against a published revision.

    Task<string> SaveBlogRenderedImageAsync(
        byte[] main,
        byte[] thumbnail,
        CancellationToken ct);

    Task<byte[]?> ReadBlogRenderedImageAsync(
        string relativePath,
        bool thumbnail,
        CancellationToken ct);

    bool BlogRenderedImageExists(
        string relativePath);

    void DeleteBlogRenderedImage(
        string relativePath);


    // Reconcile only the dedicated generated blog
    // image directory. Never scan shared originals.
    int ReconcileBlogRenderedImages(
        IReadOnlySet<string> referencedPaths,
        DateTime olderThanUtc,
        CancellationToken ct);
}
