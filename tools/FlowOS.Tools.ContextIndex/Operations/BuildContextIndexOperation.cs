using FlowOS.Tools.ContextIndex.Common;
using FlowOS.Tools.ContextIndex.Models;
using FlowOS.Tools.ContextIndex.Scanner;

namespace FlowOS.Tools.ContextIndex.Operations;

public sealed record BuildContextIndexCommand(
    string RepositoryRoot,
    string[] IncludePatterns,
    string[] ExcludePatterns);

public sealed class BuildContextIndexOperation
{
    public Result<FlowOSContextIndex> Execute(BuildContextIndexCommand command)
    {
        if (!Directory.Exists(command.RepositoryRoot))
            return Result<FlowOSContextIndex>.Failure($"Repository root not found: {command.RepositoryRoot}");

        var warnings = new List<string>();
        var entries = RepositoryFileScanner.Scan(command.RepositoryRoot, warnings)
            .Where(e => ShouldInclude(e.Path, command.IncludePatterns, command.ExcludePatterns))
            .OrderBy(e => e.Path)
            .ToArray();

        var index = new FlowOSContextIndex
        {
            GeneratedAt = DateTime.UtcNow.ToString("o"),
            RepositoryRoot = command.RepositoryRoot,
            Entries = entries,
            Warnings = warnings,
        };

        return Result<FlowOSContextIndex>.Success(index);
    }

    private static bool ShouldInclude(string path, string[] includePatterns, string[] excludePatterns)
    {
        if (excludePatterns.Length > 0 && excludePatterns.Any(p => MatchesPattern(path, p)))
            return false;

        if (includePatterns.Length == 0)
            return true;

        return includePatterns.Any(p => MatchesPattern(path, p));
    }

    private static bool MatchesPattern(string path, string pattern)
    {
        // Simple prefix or substring matching; full glob support is not required for deterministic routing.
        var normalized = path.Replace('\\', '/');
        var normalizedPattern = pattern.Replace('\\', '/').TrimEnd('*').TrimEnd('/');
        return normalized.StartsWith(normalizedPattern, StringComparison.OrdinalIgnoreCase) ||
               normalized.Contains(normalizedPattern, StringComparison.OrdinalIgnoreCase);
    }
}
