using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Services;

public enum TrafficKind
{
    Person,
    Crawler
}

// CrawlerName is only set for crawlers. It is always a name from CrawlerCatalog (or "Other bot").
public readonly record struct TrafficClass(TrafficKind Kind, string? CrawlerName);

// Decides from the user agent whether a request comes from a person or from a crawler.
// A user agent can be faked, so crawlers are always "claimed" crawlers.
public static class TrafficClassifier
{
    private const int MaxUserAgentLength = 512;

    // Automated clients that are not in the catalog are counted as "Other bot", never as visitors.
    private static readonly string[] GenericBotWords =
    [
        "bot", "crawl", "spider", "slurp", "preview",
        "headless", "monitor", "facebookexternalhit",
        "curl/", "wget/", "python-requests",
        "go-http-client", "okhttp"
    ];

    private static readonly TrafficClass Person = new(TrafficKind.Person, null);
    private static readonly TrafficClass OtherBot = new(TrafficKind.Crawler, CrawlerCatalog.OtherBotName);

    public static TrafficClass Classify(string? userAgent)
    {
        // A request with no user agent is not a normal browser.
        if (string.IsNullOrWhiteSpace(userAgent)) return OtherBot;

        if (userAgent.Length > MaxUserAgentLength)
            userAgent = userAgent[..MaxUserAgentLength];

        foreach (var known in CrawlerCatalog.Known)
        {
            if (userAgent.Contains(known.UserAgentToken, StringComparison.OrdinalIgnoreCase))
                return new TrafficClass(TrafficKind.Crawler, known.Name);
        }

        foreach (var word in GenericBotWords)
        {
            if (userAgent.Contains(word, StringComparison.OrdinalIgnoreCase))
                return OtherBot;
        }

        return Person;
    }
}
