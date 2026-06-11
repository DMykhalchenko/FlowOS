using System.Text.RegularExpressions;

namespace FlowOS.Tools.GitHub.Traceability;

public sealed record ParsedTraceFields(
    string? TraceIds,
    string? TraceScope,
    string? InvariantsCovered,
    string? EventsAffected,
    string? CommandQueryScope,
    bool HasParentRelation);

public static class TraceBodyParser
{
    private static readonly Regex ParentRelationPattern =
        new(@"Parent relation[:\s]+#?\d+", RegexOptions.IgnoreCase | RegexOptions.Multiline);

    public static ParsedTraceFields Parse(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
            return new ParsedTraceFields(null, null, null, null, null, false);

        var lines = body.Split('\n');
        return new ParsedTraceFields(
            TraceIds: ExtractField(lines, "Trace IDs", "Trace ID"),
            TraceScope: ExtractField(lines, "Trace Scope"),
            InvariantsCovered: ExtractField(lines, "Invariants Covered"),
            EventsAffected: ExtractField(lines, "Events Affected"),
            CommandQueryScope: ExtractField(lines, "Command/Query Scope"),
            HasParentRelation: ParentRelationPattern.IsMatch(body));
    }

    public static bool IsTrcTbd(string? traceIds)
        => traceIds is not null
        && traceIds.Contains("TRC-TBD", StringComparison.OrdinalIgnoreCase);

    public static bool HasValidTraceId(string? traceIds)
        => !string.IsNullOrWhiteSpace(traceIds)
        && !IsTrcTbd(traceIds);

    public static bool IsMissing(string? value)
        => string.IsNullOrWhiteSpace(value)
        || value.Equals("N/A", StringComparison.OrdinalIgnoreCase)
        || value.Equals("TBD", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Extracts a field value in either the inline form (<c>Label: value</c>) or the GitHub
    /// issue-form heading form (<c>## Label</c> / <c>### Label</c> with the value on the next
    /// non-empty line). The first matching <paramref name="labels"/> alias wins.
    /// </summary>
    private static string? ExtractField(string[] lines, params string[] labels)
    {
        for (var i = 0; i < lines.Length; i++)
        {
            var trimmed = lines[i].Trim();

            foreach (var label in labels)
            {
                // Inline: "Label: value"
                if (trimmed.StartsWith(label + ":", StringComparison.OrdinalIgnoreCase))
                {
                    var value = trimmed[(label.Length + 1)..].Trim();
                    return string.IsNullOrWhiteSpace(value) ? null : value;
                }

                // Heading: "## Label" / "### Label" → value on the next non-empty, non-heading line.
                if (trimmed.StartsWith("#", StringComparison.Ordinal)
                    && trimmed.TrimStart('#').Trim().Equals(label, StringComparison.OrdinalIgnoreCase))
                {
                    for (var j = i + 1; j < lines.Length; j++)
                    {
                        var next = lines[j].Trim();
                        if (next.Length == 0)
                            continue;
                        if (next.StartsWith("#", StringComparison.Ordinal))
                            break;
                        return next;
                    }

                    return null;
                }
            }
        }

        return null;
    }
}
