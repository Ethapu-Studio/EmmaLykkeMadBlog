using System.Globalization;
using System.Text;
using System.Xml;
using EmmaLykkeMadBlog.DTOs;
using EmmaLykkeMadBlog.Services.Interfaces;
using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Endpoints;

public static class SitemapEndpoints
{
    private const string SitemapNamespace =
        "http://www.sitemaps.org/schemas/sitemap/0.9";

    private static readonly SemaphoreSlim ReadGate =
        new(2, 2);

    private static readonly string[] PermanentUrls =
    [
        PublicWebsiteUrls.Origin + "/",
        PublicWebsiteUrls.Recipes,
        PublicWebsiteUrls.Blog,
        PublicWebsiteUrls.Origin + "/om-kontakt",
        PublicWebsiteUrls.Origin + "/cookiepolitik",
        PublicWebsiteUrls.Origin + "/privatlivspolitik"
    ];

    public static void MapSitemapEndpoints(
        this WebApplication app)
    {
        app.MapMethods(
                "/sitemap.xml",
                ["GET", "HEAD"],
                GetSitemapAsync)
            .AllowAnonymous();

        app.MapMethods(
                "/robots.txt",
                ["GET", "HEAD"],
                GetRobots)
            .AllowAnonymous();
    }

    private static async Task GetSitemapAsync(
        HttpContext http,
        ISitemapApiClient api,
        IRecipeApiClient recipes,
        ILoggerFactory loggerFactory,
        CancellationToken ct)
    {
        http.Response.Headers["Cache-Control"] =
            "no-store, max-age=0";

        if (!await ReadGate.WaitAsync(0, ct))
        {
            await WriteUnavailableAsync(http, "30", ct);
            return;
        }

        try
        {
            var result = await api.GetAsync(ct);

            if (result.Status != ApiStatus.Ok ||
                result.Value is null)
            {
                await WriteUnavailableAsync(http, "60", ct);
                return;
            }

            var entries = result.Value.Entries;

            if (entries is null ||
                entries.Count > SitemapRules.MaxContentEntries)
            {
                await WriteUnavailableAsync(http, "300", ct);
                return;
            }

            var categoryUrls = await GetCategoryUrlsAsync(
                recipes,
                loggerFactory,
                ct);

            var document = CreateDocument(
                entries,
                categoryUrls,
                ct);

            if (document is null)
            {
                loggerFactory
                    .CreateLogger("SitemapEndpoints")
                    .LogWarning(
                        "Sitemap generation rejected invalid or oversized public data");

                await WriteUnavailableAsync(http, "300", ct);
                return;
            }

            await WriteResponseAsync(
                http,
                document,
                "application/xml; charset=utf-8",
                StatusCodes.Status200OK,
                ct);
        }
        finally
        {
            ReadGate.Release();
        }
    }

    private static async Task<IReadOnlyList<string>> GetCategoryUrlsAsync(
        IRecipeApiClient recipes,
        ILoggerFactory loggerFactory,
        CancellationToken ct)
    {
        var taxonomy = await recipes.GetTaxonomyAsync(ct);

        if (taxonomy.Status != ApiStatus.Ok ||
            taxonomy.Value is null)
        {
            // The sitemap stays valid without category pages;
            // they are left out until the data is available again.
            loggerFactory
                .CreateLogger("SitemapEndpoints")
                .LogWarning(
                    "Sitemap generated without recipe categories: taxonomy unavailable");

            return [];
        }

        return taxonomy.Value.Categories
            .Where(c => PublicWebsiteUrls.IsValidSlug(c.Slug))
            .Where(c => c.RecipeCount >=
                PublicWebsiteUrls.MinRecipesForIndexableCategory)
            .Select(c => PublicWebsiteUrls.RecipeListing(c.Slug))
            .Where(u => u is not null)
            .Select(u => u!)
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    private static byte[]? CreateDocument(
        IReadOnlyList<SitemapContentEntry> entries,
        IReadOnlyList<string> categoryUrls,
        CancellationToken ct)
    {
        if (entries.Count >
            SitemapRules.MaxDocumentUrls - PermanentUrls.Length - categoryUrls.Count)
        {
            return null;
        }

        var seen = new HashSet<string>(
            StringComparer.Ordinal);

        using var buffer = new MemoryStream();

        var settings = new XmlWriterSettings
        {
            Encoding = new UTF8Encoding(false),
            Indent = true,
            CloseOutput = false,
            CheckCharacters = true
        };

        using (var writer = XmlWriter.Create(buffer, settings))
        {
            writer.WriteStartDocument();

            writer.WriteStartElement(
                "urlset",
                SitemapNamespace);

            foreach (var url in PermanentUrls)
            {
                if (!seen.Add(url))
                    return null;

                WriteEntry(writer, url, null);
            }

            foreach (var categoryUrl in categoryUrls)
            {
                if (!seen.Add(categoryUrl))
                    return null;

                WriteEntry(writer, categoryUrl, null);
            }

            foreach (var entry in entries)
            {
                ct.ThrowIfCancellationRequested();

                if (entry is null)
                    return null;

                var url = entry.Kind switch
                {
                    SitemapContentKind.Recipe =>
                        PublicWebsiteUrls.Recipe(entry.Slug),

                    SitemapContentKind.Article =>
                        PublicWebsiteUrls.Article(entry.Slug),

                    _ => null
                };

                if (url is null || !seen.Add(url))
                    return null;

                var modified = entry.UpdatedAt == default
                    ? null
                    : FormatTimestamp(entry.UpdatedAt);

                WriteEntry(writer, url, modified);

                writer.Flush();

                if (buffer.Length >
                    SitemapRules.MaxDocumentBytes)
                {
                    return null;
                }
            }

            writer.WriteEndElement();
            writer.WriteEndDocument();
        }

        if (buffer.Length > SitemapRules.MaxDocumentBytes)
            return null;

        return buffer.ToArray();
    }

    private static void WriteEntry(
        XmlWriter writer,
        string url,
        string? modified)
    {
        writer.WriteStartElement(
            "url",
            SitemapNamespace);

        writer.WriteElementString(
            "loc",
            SitemapNamespace,
            url);

        if (modified is not null)
        {
            writer.WriteElementString(
                "lastmod",
                SitemapNamespace,
                modified);
        }

        writer.WriteEndElement();
    }

    private static string FormatTimestamp(DateTime value)
    {
        var utc = value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
        };

        return utc.ToString(
            "yyyy-MM-dd'T'HH:mm:ss'Z'",
            CultureInfo.InvariantCulture);
    }

    private static Task GetRobots(
        HttpContext http,
        CancellationToken ct)
    {
        // Crawl guidance only. Private content remains
        // protected by authentication and authorization.
        var text =
            "User-agent: *\n" +
            "Disallow: /admin/\n" +
            "Disallow: /nulstil-adgangskode\n" +
            "\n" +
            "Sitemap: " + PublicWebsiteUrls.Sitemap + "\n";

        var bytes = Encoding.UTF8.GetBytes(text);

        http.Response.Headers["Cache-Control"] =
            "public, max-age=3600";

        return WriteResponseAsync(
            http,
            bytes,
            "text/plain; charset=utf-8",
            StatusCodes.Status200OK,
            ct);
    }

    private static Task WriteUnavailableAsync(
        HttpContext http,
        string retryAfter,
        CancellationToken ct)
    {
        http.Response.Headers["Retry-After"] =
            retryAfter;

        return WriteResponseAsync(
            http,
            Encoding.UTF8.GetBytes(
                "Sitemap kan ikke hentes lige nu."),
            "text/plain; charset=utf-8",
            StatusCodes.Status503ServiceUnavailable,
            ct);
    }

    private static async Task WriteResponseAsync(
        HttpContext http,
        byte[] content,
        string contentType,
        int statusCode,
        CancellationToken ct)
    {
        http.Response.StatusCode = statusCode;
        http.Response.ContentType = contentType;
        http.Response.ContentLength = content.Length;

        if (!HttpMethods.IsHead(http.Request.Method))
        {
            await http.Response.Body.WriteAsync(
                content.AsMemory(),
                ct);
        }
    }
}
