using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using EmmaLykkeMadBlog.Utility.Models;

namespace EmmaLykkeMadBlog.Infrastructure.Models;

[Table("website_settings")]
public sealed class WebsiteSettings
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.None)]
    [Column("id")]
    public int Id { get; set; } = 1;

    [Required, MaxLength(7)]
    [Column("primary_color")]
    public string Primary { get; set; } =
        WebsitePalette.Default.Primary;

    [Required, MaxLength(7)]
    [Column("primary_hover_color")]
    public string PrimaryHover { get; set; } =
        WebsitePalette.Default.PrimaryHover;

    [Required, MaxLength(7)]
    [Column("header_background")]
    public string HeaderBackground { get; set; } =
        WebsitePalette.Default.HeaderBackground;

    [Required, MaxLength(7)]
    [Column("page_background")]
    public string PageBackground { get; set; } =
        WebsitePalette.Default.PageBackground;

    [Required, MaxLength(7)]
    [Column("surface_color")]
    public string Surface { get; set; } =
        WebsitePalette.Default.Surface;

    [Required, MaxLength(7)]
    [Column("muted_color")]
    public string Muted { get; set; } =
        WebsitePalette.Default.Muted;

    [Required, MaxLength(7)]
    [Column("border_color")]
    public string Border { get; set; } =
        WebsitePalette.Default.Border;

    [Column("updated_at")]
    [ConcurrencyCheck]
    public DateTime UpdatedAt { get; set; }

    public WebsitePalette ToPalette() => new(
        Primary, PrimaryHover, HeaderBackground,
        PageBackground, Surface, Muted, Border);

    public void ApplyPalette(WebsitePalette palette)
    {
        Primary = palette.Primary;
        PrimaryHover = palette.PrimaryHover;
        HeaderBackground = palette.HeaderBackground;
        PageBackground = palette.PageBackground;
        Surface = palette.Surface;
        Muted = palette.Muted;
        Border = palette.Border;
    }
}
