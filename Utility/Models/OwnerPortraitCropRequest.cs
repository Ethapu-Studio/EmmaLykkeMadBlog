namespace EmmaLykkeMadBlog.Utility.Models;

// The revision prevents a stale editor from replacing
// a more recently uploaded or cropped profile picture.
public sealed record OwnerPortraitCropRequest(
    Guid Revision,
    ImageCrop? Crop);
