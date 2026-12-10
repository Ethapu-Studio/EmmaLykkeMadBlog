namespace EmmaLykkeMadBlog.DTOs;

public sealed record CroppedImageProcessResult(
    byte[]? Main,
    byte[]? Thumb,
    string? ErrorCode)
{
    public bool Succeeded =>
        Main is { Length: > 0 } &&
        ErrorCode is null;

    public static CroppedImageProcessResult Failed(
        string errorCode) =>
        new(null, null, errorCode);
}
