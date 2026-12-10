namespace EmmaLykkeMadBlog.DTOs;

public sealed record SourceImageProcessResult(
    byte[]? Image,
    int Width,
    int Height,
    string? ErrorCode)
{
    public bool Succeeded =>
        Image is { Length: > 0 } &&
        Width > 0 &&
        Height > 0 &&
        ErrorCode is null;

    public static SourceImageProcessResult Failed(
        string errorCode) =>
        new(null, 0, 0, errorCode);
}
