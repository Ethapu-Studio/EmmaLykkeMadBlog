namespace EmmaLykkeMadBlog.Services.Interfaces;

public interface ISiteStatisticsFlusher
{
    // Sends the counts that are waiting in memory to the API now.
    // True when nothing is left waiting. False when sending failed and the counts were kept for the next try.
    // Safe to call at any time, also from an admin button: only one flush runs at a time.
    Task<bool> FlushAsync(CancellationToken ct);
}
