using System;
using System.Collections.Generic;
using System.Linq;

namespace EmmaLykkeMadBlog.Utility.Models;

public enum CrawlerKind
{
    SearchEngine = 1,
    AiCrawler = 2,
    SeoTool = 3,
    SocialPreview = 4,
    Other = 5
}

// Name is what is stored and shown. UserAgentToken is the text the frontend looks for in the user agent.
public sealed record CrawlerDefinition(string Name, CrawlerKind Kind, string UserAgentToken);

// The only crawler names that are ever stored. Add a name here to start counting it.
// A user agent can be faked, so these are always "claimed" crawlers.
public static class CrawlerCatalog
{
    public const string OtherBotName = "Other bot";

    public static readonly IReadOnlyList<CrawlerDefinition> Known = new CrawlerDefinition[]
    {
        new("Googlebot", CrawlerKind.SearchEngine, "Googlebot"),
        new("Bingbot", CrawlerKind.SearchEngine, "bingbot"),
        new("DuckDuckBot", CrawlerKind.SearchEngine, "DuckDuckBot"),
        new("YandexBot", CrawlerKind.SearchEngine, "YandexBot"),
        new("Baiduspider", CrawlerKind.SearchEngine, "Baiduspider"),
        new("Applebot", CrawlerKind.SearchEngine, "Applebot"),
        new("GPTBot", CrawlerKind.AiCrawler, "GPTBot"),
        new("ClaudeBot", CrawlerKind.AiCrawler, "ClaudeBot"),
        new("PerplexityBot", CrawlerKind.AiCrawler, "PerplexityBot"),
        new("AhrefsBot", CrawlerKind.SeoTool, "AhrefsBot"),
        new("SemrushBot", CrawlerKind.SeoTool, "SemrushBot"),
        new("Facebook preview", CrawlerKind.SocialPreview, "facebookexternalhit"),
        new("LinkedInBot", CrawlerKind.SocialPreview, "LinkedInBot"),
        new("Twitterbot", CrawlerKind.SocialPreview, "Twitterbot")
    };

    private static readonly HashSet<string> Names =
        new(Known.Select(c => c.Name).Append(OtherBotName), StringComparer.Ordinal);

    public static bool IsKnownName(string? name) =>
        name is not null && Names.Contains(name);
}
