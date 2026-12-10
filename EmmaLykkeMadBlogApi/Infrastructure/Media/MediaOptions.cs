namespace EmmaLykkeMadBlog.Infrastructure.Media;

public class MediaOptions
{
    public const string SectionName = "Media";

    // The folder all recipe images live under. The frontend serves the same folder.
    public string RootPath { get; set; } = "";

    // Private source photographs must never be served
    // through the public media directory.
    public string? PrivateRootPath { get; set; }
}
