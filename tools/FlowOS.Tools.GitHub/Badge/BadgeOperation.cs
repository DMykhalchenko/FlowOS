using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FlowOS.Tools.GitHub.Badge;

public sealed record ShieldsBadgeDto(
    int SchemaVersion,
    string Label,
    string Message,
    string Color,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    bool? IsError = null);

public static class BadgeOperation
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static ShieldsBadgeDto CoverageBadge(double lineRate)
    {
        var pct = lineRate * 100;
        var message = pct.ToString("F1", CultureInfo.InvariantCulture) + "%";
        var color = pct >= 90 ? "brightgreen"
                  : pct >= 75 ? "yellowgreen"
                  : pct >= 50 ? "yellow"
                  : "red";
        return new ShieldsBadgeDto(1, "coverage", message, color);
    }

    public static ShieldsBadgeDto MilestoneBadge(string milestoneTitle, int closed, int total)
        => new(1, $"{milestoneTitle} progress", $"{closed} / {total} closed", "blue");

    public static ShieldsBadgeDto FallbackBadge()
        => new(1, "milestone", "unknown", "lightgrey", IsError: true);

    public static string Serialize(ShieldsBadgeDto badge)
        => JsonSerializer.Serialize(badge, JsonOptions);
}
