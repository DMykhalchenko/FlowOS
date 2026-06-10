using System.Text.RegularExpressions;

namespace FlowOS.Tools.GitHub.Ci;

public sealed record RoslynWarningReport(
    int TotalCount,
    IReadOnlyList<(string Code, int Count)> TopCodes);

public static partial class RoslynWarningParser
{
    // Matches Roslyn/analyzer warning codes only. MSBuild infrastructure codes (MSB*, NETSDK*)
    // are intentionally excluded — they reflect build tooling issues, not code quality.
    [GeneratedRegex(@"\bwarning\s+((?:CA|CS|IDE|SA|MA|RS)\d+)\b")]
    // Matches warning codes in MSBuild output: CS, CA, IDE, SA, NU, MSB, NETSDK, etc.
    [GeneratedRegex(@"\bwarning\s+([A-Z]{2,8}\d+)\b")]
    private static partial Regex WarningCodePattern();

    public static RoslynWarningReport Parse(string buildOutput, int maxTopCodes = 10)
    {
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var line in buildOutput.Split('\n'))
        {
            var match = WarningCodePattern().Match(line);
            if (!match.Success) continue;
            var code = match.Groups[1].Value.ToUpperInvariant();
            counts[code] = counts.TryGetValue(code, out var c) ? c + 1 : 1;
        }

        var total = counts.Values.Sum();
        var top = counts
            .OrderByDescending(kv => kv.Value)
            .Take(maxTopCodes)
            .Select(kv => (kv.Key, kv.Value))
            .ToArray();

        return new RoslynWarningReport(total, top);
    }
}
