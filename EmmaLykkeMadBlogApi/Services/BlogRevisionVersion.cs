using System.Globalization;
using EmmaLykkeMadBlog.Infrastructure.Models;

namespace EmmaLykkeMadBlog.Services;

internal static class BlogRevisionVersion
{
    // PostgreSQL timestamps retain microsecond precision.
    // Normalize before saving so returned versions remain stable.
    public static DateTime Next(DateTime? previous = null)
    {
        var ticks = DateTime.UtcNow.Ticks;
        ticks -= ticks % 10;

        if (previous.HasValue && ticks <= previous.Value.Ticks)
            ticks = previous.Value.Ticks + 10;

        return new DateTime(ticks, DateTimeKind.Utc);
    }

    public static string Create(BlogArticleRevision revision) =>
        revision.Id.ToString(CultureInfo.InvariantCulture) +
        ":" +
        revision.UpdatedAt.Ticks.ToString(
            CultureInfo.InvariantCulture);

    public static bool Matches(
        BlogArticleRevision revision,
        string? version) =>
        !string.IsNullOrEmpty(version) &&
        string.Equals(
            Create(revision),
            version,
            StringComparison.Ordinal);
}
