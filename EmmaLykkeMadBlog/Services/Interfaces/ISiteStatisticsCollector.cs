using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Services.Interfaces;

// In-memory counting. Visitor values live here for the current day only and are never saved or sent.
public interface ISiteStatisticsCollector
{
    // One page open by a person. The visitor id is null when the visitor has not accepted statistics.
    void RecordPageView(string? visitorId);

    // One request from a recognised crawler. Names that are not in CrawlerCatalog are counted as "Other bot".
    void RecordCrawler(string crawlerName);

    // Takes the counts that are not sent yet and resets them. Null when there is nothing to send.
    SiteStatisticsBatchRequest? Drain();

    // Puts counts back when sending failed, so they are tried again.
    void Restore(SiteStatisticsBatchRequest batch);
}
