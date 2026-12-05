namespace EmmaLykkeMadBlog.Infrastructure.Media;

public class MediaOptions
{
    public const string SectionName = "Media";

    // The folder all recipe images live under. The frontend serves the same folder.
    public string RootPath { get; set; } = "";
}