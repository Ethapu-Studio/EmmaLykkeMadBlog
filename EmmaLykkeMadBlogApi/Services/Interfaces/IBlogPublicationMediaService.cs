using EmmaLykkeMadBlog.Infrastructure.Models;

namespace EmmaLykkeMadBlog.Services.Interfaces;

public sealed class BlogPublicationMediaException(
    string code)
    : Exception("Blog publication media preparation failed.")
{
    public string Code { get; } = code;
}

/// <summary>
/// Prepares immutable rendered photographs in private
/// storage. Does not publish articles or commit database
/// changes.
/// </summary>
public interface IBlogPublicationMediaService
{
    Task PrepareAsync(
        BlogArticleRevision target,
        BlogArticleRevision? previousPublished,
        ICollection<string> createdPaths,
        CancellationToken ct);
}
