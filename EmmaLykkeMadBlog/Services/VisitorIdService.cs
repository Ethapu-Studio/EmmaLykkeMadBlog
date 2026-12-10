using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using EmmaLykkeMadBlog.Services.Interfaces;

namespace EmmaLykkeMadBlog.Services;

public sealed class VisitorIdService(
    TimeProvider clock,
    CookieConsentService consent) : IVisitorIdService
{
    private static readonly object RequestKey = new();

    private readonly object gate = new();
    private DateOnly saltDay;
    private byte[] salt = [];

    public void Prepare(HttpContext http)
    {
        if (!consent.AllowsStatistics(http.Request))
        {
            if (http.Request.Cookies.ContainsKey(
                CookieConsentService.VisitorCookieName))
            {
                consent.DeleteVisitorCookie(http.Response);
            }

            return;
        }

        http.Request.Cookies.TryGetValue(
            CookieConsentService.VisitorCookieName,
            out var visitor);

        if (visitor is null ||
            visitor.Length != 64 ||
            !visitor.All(char.IsAsciiHexDigit))
        {
            visitor = Convert.ToHexString(
                RandomNumberGenerator.GetBytes(32));

            http.Response.Headers["Cache-Control"] = "no-store";

            http.Response.Cookies.Append(
                CookieConsentService.VisitorCookieName,
                visitor,
                new CookieOptions
                {
                    Path = "/",
                    Secure = true,
                    HttpOnly = true,
                    SameSite = SameSiteMode.Lax,
                    IsEssential = false,
                    MaxAge = TimeSpan.FromDays(180),
                    Expires = clock.GetUtcNow().AddDays(180)
                });
        }

        var hash = HMACSHA256.HashData(
            CurrentSalt(),
            Encoding.UTF8.GetBytes(visitor.ToUpperInvariant()));

        http.Items[RequestKey] =
            Base64Url.EncodeToString(hash.AsSpan(0, 16));
    }

    public string? GetDailyId(HttpContext http)
    {
        return http.Items.TryGetValue(RequestKey, out var value)
            ? value as string
            : null;
    }

    private byte[] CurrentSalt()
    {
        var today = DateOnly.FromDateTime(
            clock.GetUtcNow().UtcDateTime);

        lock (gate)
        {
            if (today != saltDay)
            {
                salt = RandomNumberGenerator.GetBytes(32);
                saltDay = today;
            }

            return salt;
        }
    }
}
