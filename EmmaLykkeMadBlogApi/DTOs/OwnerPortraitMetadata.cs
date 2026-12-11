using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.DTOs;

// Private storage metadata. Never returned to the browser.
public sealed record OwnerPortraitMetadata(
    Guid SourceImageId,
    ImageCrop Crop,
    Guid Revision,
    string PublishedSha256)
{
    public bool IsValid() =>
        SourceImageId != Guid.Empty &&
        Revision != Guid.Empty &&
        Crop is not null &&
        Crop.IsValid() &&
        PublishedSha256 is { Length: 64 } &&
        PublishedSha256.All(Uri.IsHexDigit);
}

// Retain the previous state during publication so
// interrupted replacements can still be resolved safely.
internal sealed record OwnerPortraitMetadataEnvelope(
    OwnerPortraitMetadata Current,
    OwnerPortraitMetadata? Previous);
