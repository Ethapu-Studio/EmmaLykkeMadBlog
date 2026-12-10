namespace EmmaLykkeMadBlog.Utility.Models;

public sealed record WebsitePalette(
    string Primary,
    string PrimaryHover,
    string HeaderBackground,
    string PageBackground,
    string Surface,
    string Muted,
    string Border)
{
    public static WebsitePalette Default { get; } = new(
        "#2d170e",
        "#48291c",
        "#faf7f2",
        "#ffffff",
        "#ffffff",
        "#6b6a63",
        "#e3ddd1");

    public static bool IsHex(string? value) =>
        value is { Length: 7 } &&
        value[0] == '#' &&
        value.Skip(1).All(char.IsAsciiHexDigit);

    public bool IsValid()
    {
        string[] colors =
        [
            Primary, PrimaryHover, HeaderBackground,
            PageBackground, Surface, Muted, Border
        ];

        if (!colors.All(IsHex))
            return false;

        string[] backgrounds =
        [
            HeaderBackground, PageBackground, Surface
        ];

        return backgrounds.All(background =>
            Contrast(Primary, background) >= 4.5 &&
            Contrast(Muted, background) >= 4.5 &&
            Contrast("#2b2b28", background) >= 4.5)
            && Contrast("#ffffff", Primary) >= 4.5
            && Contrast("#ffffff", PrimaryHover) >= 4.5;
    }

    private static double Contrast(string first, string second)
    {
        var a = Luminance(first);
        var b = Luminance(second);

        return (Math.Max(a, b) + 0.05) /
               (Math.Min(a, b) + 0.05);
    }

    private static double Luminance(string color)
    {
        static double Linear(int value)
        {
            var channel = value / 255.0;

            return channel <= 0.04045
                ? channel / 12.92
                : Math.Pow((channel + 0.055) / 1.055, 2.4);
        }

        return
            0.2126 * Linear(Convert.ToInt32(color.Substring(1, 2), 16)) +
            0.7152 * Linear(Convert.ToInt32(color.Substring(3, 2), 16)) +
            0.0722 * Linear(Convert.ToInt32(color.Substring(5, 2), 16));
    }
}
