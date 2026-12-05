namespace EmmaLykkeMadBlog.DTOs;

// The two standard images, or an error code.
public record ImageProcessResult(byte[]? Main, byte[]? Thumb, string? ErrorCode)
{
    public bool Succeeded => ErrorCode is null && Main is not null && Thumb is not null;

    public static ImageProcessResult Failed(string code) => new(null, null, code);
}