using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Services;

public class AuthOptions
{
    public const string SectionName = "Auth";

    // Where the links in emails point (the Blazor frontend, not the API).
    public string FrontendBaseUrl { get; set; } = PublicWebsiteUrls.Origin;

    // Optional security notification after successful
    // administrator login. Disabled by default.
    public bool SendAdminLoginNotifications { get; set; } = false;

    public bool HasValidFrontendBaseUrl()
    {
        return Uri.TryCreate(
                FrontendBaseUrl,
                UriKind.Absolute,
                out var uri) &&
            uri.Scheme == Uri.UriSchemeHttps &&
            string.Equals(
                uri.Host,
                "emmalykke.dk",
                StringComparison.OrdinalIgnoreCase) &&
            uri.IsDefaultPort &&
            string.IsNullOrEmpty(uri.UserInfo) &&
            uri.AbsolutePath == "/" &&
            string.IsNullOrEmpty(uri.Query) &&
            string.IsNullOrEmpty(uri.Fragment);
    }
}
