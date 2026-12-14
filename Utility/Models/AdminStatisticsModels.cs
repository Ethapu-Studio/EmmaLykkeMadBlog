using System;
using System.Collections.Generic;

namespace EmmaLykkeMadBlog.Utility.Models;

public static class AdminStatisticsRules
{
    // The periods the statistics can be shown for, in days.
    public static readonly IReadOnlyList<int> AllowedDays = [7, 30, 90];

    // How many recipes and articles the top lists hold.
    public const int TopCount = 10;

    // How old the numbers can be: counts are saved in batches.
    // Must match the flush intervals of the statistics services.
    public const int DataDelayMinutes = 3;
}

// Page views are people only. ConsentedPageViews and UniqueVisitors only cover visitors who accepted statistics.
public sealed record AdminStatisticsDay(
    DateOnly Date,
    int PageViews,
    int ConsentedPageViews,
    int UniqueVisitors);

// UniqueVisitors here is the sum of each day's unique visitors, so a returning visitor counts once per day.
public sealed record AdminStatisticsOverview(
    int PageViews,
    int ConsentedPageViews,
    int UniqueVisitors,
    IReadOnlyList<AdminStatisticsDay> Days);

// UniqueClicks is the sum of each day's unique visitors for this recipe or article.
// PreviousUniqueClicks is the same number for the period of equal length right before.
public sealed record AdminStatisticsContentRow(
    string Slug,
    string Title,
    int Views,
    int UniqueClicks,
    int PreviousUniqueClicks);

// TotalUniqueClicks counts one visitor once per day and recipe (or article), so one visitor opening
// ten different recipes gives ten, and the same recipe ten times gives one.
public sealed record AdminStatisticsContent(
    int TotalViews,
    int TotalUniqueClicks,
    IReadOnlyList<AdminStatisticsContentRow> Top);

// Kind is the name of a CrawlerKind value. Crawlers are claimed by their user agent, so they can be faked.
public sealed record AdminStatisticsCrawlerRow(
    string Name,
    string Kind,
    int Requests,
    DateOnly LastSeen);

public sealed record AdminStatisticsResponse(
    int Days,
    DateOnly From,
    DateOnly To,
    int DataDelayMinutes,
    AdminStatisticsOverview Overview,
    AdminStatisticsContent Recipes,
    AdminStatisticsContent Blog,
    IReadOnlyList<AdminStatisticsCrawlerRow> Crawlers);
