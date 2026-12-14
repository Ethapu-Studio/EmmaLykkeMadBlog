using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace EmmaLykkeMadBlog.Infrastructure.Models;

// One row per blog article per day. Counts only: no visitor data is ever stored.
// UniqueVisitors only covers visitors who accepted the statistics cookie.
[Table("blog_view_daily")]
[PrimaryKey(nameof(BlogArticleId), nameof(ViewDate))]
public sealed class BlogViewDaily
{
    [Column("blog_article_id")]
    public int BlogArticleId { get; set; }

    [ForeignKey(nameof(BlogArticleId))]
    public BlogArticle BlogArticle { get; set; } = null!;

    [Column("view_date", TypeName = "date")]
    public DateOnly ViewDate { get; set; }

    [Column("views")]
    public int Views { get; set; }

    [Column("unique_visitors")]
    public int UniqueVisitors { get; set; }
}

// One row per day for the whole site. Counts only: no visitor data is ever stored.
[Table("site_visit_daily")]
public sealed class SiteVisitDaily
{
    [Key]
    [Column("visit_date", TypeName = "date")]
    public DateOnly VisitDate { get; set; }

    // Page opens by people (bots excluded), whatever their cookie choice.
    [Column("page_views")]
    public int PageViews { get; set; }

    // Page opens by visitors who accepted the statistics cookie.
    [Column("consented_page_views")]
    public int ConsentedPageViews { get; set; }

    // Distinct visitors per day among those who accepted the statistics cookie.
    [Column("unique_visitors")]
    public int UniqueVisitors { get; set; }
}

// One row per crawler name per day. Only the recognised name is stored, never a user agent text or an address.
[Table("crawler_visit_daily")]
[PrimaryKey(nameof(CrawlerName), nameof(VisitDate))]
public sealed class CrawlerVisitDaily
{
    [Required, MaxLength(64), Column("crawler_name")]
    public string CrawlerName { get; set; } = null!;

    [Column("visit_date", TypeName = "date")]
    public DateOnly VisitDate { get; set; }

    [Column("requests")]
    public int Requests { get; set; }
}