namespace EmmaLykkeMadBlog.Services.Interfaces;

public interface IBlogViewService
{
    // True when the article exists and is published (the view is then counted).
    Task<bool> RegisterViewAsync(string slug, string visitorId, CancellationToken ct);

    // Saves the counts that are waiting in memory. Failures are logged and the counts are kept for the next try.
    Task FlushAsync(CancellationToken ct);
}
