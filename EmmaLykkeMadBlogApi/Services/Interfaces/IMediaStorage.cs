namespace EmmaLykkeMadBlog.Services.Interfaces;

public interface IMediaStorage
{
    // Writes the main image and its small copy under random names. Returns the main image's relative path.
    Task<string> SaveRecipeImageAsync(byte[] main, byte[] thumb, DateTime utcNow, CancellationToken ct);

    // Deletes both files. Only paths of exactly our own shape are accepted, and a missing file is not an error.
    void DeleteRecipeImage(string relativePath);

    Task SaveOwnerPortraitAsync(
        byte[] image, CancellationToken ct);
}