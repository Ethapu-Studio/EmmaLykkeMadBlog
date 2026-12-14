namespace EmmaLykkeMadBlog.Services.Interfaces;

public interface IBlogViewTracker
{
    // Counts one view of a blog article. Expected failures never reach the caller, and the call never waits long.
    Task TrackAsync(HttpContext http, string slug, CancellationToken ct);
}
