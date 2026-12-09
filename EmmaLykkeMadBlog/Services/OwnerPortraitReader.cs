using EmmaLykkeMadBlog.Utility.Models;
using Microsoft.Extensions.FileProviders;

namespace EmmaLykkeMadBlog.Services;

public sealed class OwnerPortraitReader(
    PhysicalFileProvider files)
{
    public string? GetUrl()
    {
        var file = files.GetFileInfo(
            OwnerPortraitSpec.RelativePath);

        if (!file.Exists || file.IsDirectory)
            return null;

        var version = file.LastModified.UtcDateTime.Ticks;

        return MediaUrls.Main(
            OwnerPortraitSpec.RelativePath)
            + $"?v={version}";
    }
}