using System.Text.RegularExpressions;

namespace FlowOS.Tools.GitHub.Ci;

public sealed record FormatCheckResult(bool HasViolations, IReadOnlyList<string> ViolatedFiles);

public static partial class FormatCheckParser
{
    // Matches Linux-style source paths produced by dotnet format inside the container.
    // Longer extensions listed first so alternation does not short-circuit (e.g. cs before cshtml).
    [GeneratedRegex(@"/src/[^\s:,()]+\.(?:cshtml|razor|vb|fs|cs)")]
    private static partial Regex SourcePathPattern();

    public static FormatCheckResult Parse(string formatOutput, int formatExitCode)
    {
        if (formatExitCode == 0)
            return new FormatCheckResult(false, []);

        // Non-zero exit from a tool that never completed (e.g. restore error) is not a violation.
        // "Format complete" appears in every successful dotnet format run regardless of violations.
        var toolCompleted = formatOutput.Contains("Format complete", StringComparison.OrdinalIgnoreCase);
        if (!toolCompleted)
            return new FormatCheckResult(false, []);

        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in formatOutput.Split('\n'))
        {
            var match = SourcePathPattern().Match(line);
            if (match.Success)
                files.Add(match.Value.Trim());
        }

        return new FormatCheckResult(true, [.. files.OrderBy(f => f, StringComparer.OrdinalIgnoreCase)]);
    }
}
