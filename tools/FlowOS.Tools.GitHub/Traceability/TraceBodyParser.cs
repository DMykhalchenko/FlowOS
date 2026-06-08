using System.Text.RegularExpressions;

namespace FlowOS.Tools.GitHub.Traceability;

public sealed record ParsedTraceFields(
    string? TraceIds,
    string? InvariantsCovered,
    string? EventsAffected,
    string? CommandQueryScope,
    bool HasParentRelation);

public static class TraceBodyParser
{
    private static readonly Regex TraceIdsPattern =
        new(@"Trace IDs?:\s*(.+)", RegexOptions.IgnoreCase | RegexOptions.Multiline);

    private static readonly Regex InvariantsPattern =
        new(@"Invariants Covered:\s*(.+)", RegexOptions.IgnoreCase | RegexOptions.Multiline);

    private static readonly Regex EventsPattern =
        new(@"Events Affected:\s*(.+)", RegexOptions.IgnoreCase | RegexOptions.Multiline);

    private static readonly Regex CommandQueryPattern =
        new(@"Command/Query Scope:\s*(.+)", RegexOptions.IgnoreCase | RegexOptions.Multiline);

    private static readonly Regex ParentRelationPattern =
        new(@"Parent relation[:\s]+#?\d+", RegexOptions.IgnoreCase | RegexOptions.Multiline);

    public static ParsedTraceFields Parse(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
            return new ParsedTraceFields(null, null, null, null, false);

        return new ParsedTraceFields(
            TraceIds: ExtractValue(TraceIdsPattern, body),
            InvariantsCovered: ExtractValue(InvariantsPattern, body),
            EventsAffected: ExtractValue(EventsPattern, body),
            CommandQueryScope: ExtractValue(CommandQueryPattern, body),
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

    private static string? ExtractValue(Regex pattern, string body)
    {
        var match = pattern.Match(body);
        return match.Success ? match.Groups[1].Value.Trim() : null;
    }
}
