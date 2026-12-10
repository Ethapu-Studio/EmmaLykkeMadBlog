using System.Globalization;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace EmmaLykkeMadBlog.Services;

public enum CookieConsentChoice
{
    NecessaryOnly,
    Statistics
}

public sealed class CookieConsentService
{
    public const string ConsentCookieName =
        "__Host-emmalykke-consent";

    public const string VisitorCookieName =
        "__Host-emmalykke-visitor";

    public const int ConsentVersion = 2;

    private static readonly TimeSpan Lifetime =
        TimeSpan.FromDays(180);

    private readonly IDataProtector protector;
    private readonly TimeProvider clock;

    public CookieConsentService(
        IDataProtectionProvider protection,
        TimeProvider clock)
    {
        protector = protection.CreateProtector(
            "EmmaLykkeMadBlog.CookieConsent.v1");

        this.clock = clock;
    }

    public CookieConsentChoice? Read(HttpRequest request)
    {
        if (!request.Cookies.TryGetValue(
                ConsentCookieName, out var value) ||
            string.IsNullOrWhiteSpace(value) ||
            value.Length > 1024)
        {
            return null;
        }

        try
        {
            var payload = protector.Unprotect(value);
            var parts = payload.Split('|');

            if (parts.Length != 3 ||
                parts[0] != ConsentVersion.ToString(
                    CultureInfo.InvariantCulture))
            {
                return null;
            }

            if (!long.TryParse(
                    parts[2],
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out var timestamp))
            {
                return null;
            }

            var issuedAt =
                DateTimeOffset.FromUnixTimeSeconds(timestamp);

            var now = clock.GetUtcNow();

            if (issuedAt > now ||
                now - issuedAt >= Lifetime)
            {
                return null;
            }

            return parts[1] switch
            {
                "necessary" =>
                    CookieConsentChoice.NecessaryOnly,

                "statistics" =>
                    CookieConsentChoice.Statistics,

                _ => null
            };
        }
        catch (CryptographicException)
        {
            return null;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    public bool AllowsStatistics(HttpRequest request) =>
        Read(request) == CookieConsentChoice.Statistics;

    public void Save(
        HttpResponse response,
        CookieConsentChoice choice)
    {
        var now = clock.GetUtcNow();

        var selected = choice switch
        {
            CookieConsentChoice.NecessaryOnly =>
                "necessary",

            CookieConsentChoice.Statistics =>
                "statistics",

            _ => throw new ArgumentOutOfRangeException(
                nameof(choice))
        };

        var payload = string.Join(
            "|",
            ConsentVersion.ToString(
                CultureInfo.InvariantCulture),
            selected,
            now.ToUnixTimeSeconds().ToString(
                CultureInfo.InvariantCulture));

        response.Cookies.Append(
            ConsentCookieName,
            protector.Protect(payload),
            new CookieOptions
            {
                Path = "/",
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.Lax,
                IsEssential = true,
                Expires = now.Add(Lifetime),
                MaxAge = Lifetime
            });

        if (choice == CookieConsentChoice.NecessaryOnly)
        {
            DeleteVisitorCookie(response);
        }
    }

    public void DeleteVisitorCookie(HttpResponse response)
    {
        response.Cookies.Delete(
            VisitorCookieName,
            new CookieOptions
            {
                Path = "/",
                Secure = true,
                HttpOnly = true,
                SameSite = SameSiteMode.Lax
            });
    }
}
