using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace EmmaLykkeMadBlog.Utility.Models;

// Counts collected by the frontend server for one or more days and sent in one batch.
// Only numbers and crawler names from CrawlerCatalog: no addresses, no user agent text and no visitor values.
public sealed class SiteStatisticsBatchRequest
{
    public List<SiteStatisticsDay> Days { get; set; } = new();
}

public sealed class SiteStatisticsDay
{
    public DateOnly Day { get; set; }

    // Page opens by people (bots excluded), whatever their cookie choice.
    [Range(0, SiteStatisticsRules.MaxCount)]
    public int PageViews { get; set; }

    // Page opens by visitors who accepted the statistics cookie.
    [Range(0, SiteStatisticsRules.MaxCount)]
    public int ConsentedPageViews { get; set; }

    // Visitors seen for the first time today among those who accepted the statistics cookie.
    [Range(0, SiteStatisticsRules.MaxCount)]
    public int NewUniqueVisitors { get; set; }

    public List<CrawlerCount> Crawlers { get; set; } = new();
}

public sealed class CrawlerCount
{
    [Required, StringLength(64, MinimumLength = 1)]
    public string Name { get; set; } = "";

    [Range(1, SiteStatisticsRules.MaxCount)]
    public int Requests { get; set; }
}

public static class SiteStatisticsRules
{
    // Today and the two days before it.
    public const int MaxDaysPerBatch = 3;

    public const int MaxCrawlersPerDay = 40;

    // A sanity ceiling for one batch, far above what a batch of a few minutes can hold.
    public const int MaxCount = 5_000_000;
}
