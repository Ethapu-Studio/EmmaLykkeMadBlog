using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.DTOs;

// Server-side representation of an authorized
// retained portrait source.
public sealed record OwnerPortraitSourceResponse(
    byte[] Image,
    ImageCrop Crop,
    Guid Revision);
