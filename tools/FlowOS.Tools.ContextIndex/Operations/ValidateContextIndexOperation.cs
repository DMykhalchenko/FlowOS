using FlowOS.Tools.ContextIndex.Common;
using FlowOS.Tools.ContextIndex.Models;

namespace FlowOS.Tools.ContextIndex.Operations;

public sealed record ValidateContextIndexCommand(
    FlowOSContextIndex Index,
    string RepositoryRoot,
    TimeSpan MaxAge);

public sealed record ContextIndexValidationResult(
    bool IsValid,
    IReadOnlyList<string> MissingPaths,
    IReadOnlyList<string> StaleEntries,
    IReadOnlyList<string> SchemaViolations);

public sealed class ValidateContextIndexOperation
{
    public Result<ContextIndexValidationResult> Execute(ValidateContextIndexCommand command)
    {
        var missingPaths = new List<string>();
        var staleEntries = new List<string>();
        var schemaViolations = new List<string>();

        var staleThreshold = DateTime.UtcNow - command.MaxAge;

        foreach (var entry in command.Index.Entries)
        {
            ValidateEntry(entry, command.RepositoryRoot, staleThreshold, missingPaths, staleEntries, schemaViolations);
        }

        var result = new ContextIndexValidationResult(
            IsValid: missingPaths.Count == 0 && schemaViolations.Count == 0,
            MissingPaths: missingPaths,
            StaleEntries: staleEntries,
            SchemaViolations: schemaViolations);

        return Result<ContextIndexValidationResult>.Success(result);
    }

    private static void ValidateEntry(
        ContextIndexEntry entry,
        string repositoryRoot,
        DateTime staleThreshold,
        List<string> missingPaths,
        List<string> staleEntries,
        List<string> schemaViolations)
    {
        if (string.IsNullOrWhiteSpace(entry.Id))
            schemaViolations.Add($"Entry at '{entry.Path}' has empty id.");

        if (string.IsNullOrWhiteSpace(entry.Kind))
            schemaViolations.Add($"Entry '{entry.Id}' has empty kind.");

        if (string.IsNullOrWhiteSpace(entry.Path))
            schemaViolations.Add($"Entry '{entry.Id}' has empty path.");

        if (entry.Topics is null || entry.Topics.Length == 0)
            schemaViolations.Add($"Entry '{entry.Id}' has no topics.");

        if (entry.RelevantTo is null || entry.RelevantTo.Length == 0)
            schemaViolations.Add($"Entry '{entry.Id}' has no relevantTo values.");

        if (entry.SourceOfTruthRank < 1 || entry.SourceOfTruthRank > 3)
            schemaViolations.Add($"Entry '{entry.Id}' has invalid sourceOfTruthRank {entry.SourceOfTruthRank} (must be 1–3).");

        // source-module entries are directories; generated-reports may not be committed
        if (entry.Kind is "doc" or "config" or "template")
        {
            var full = Path.Combine(repositoryRoot, entry.Path.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(full))
                missingPaths.Add(entry.Path);
        }

        if (DateTime.TryParse(entry.LastIndexedUtc, out var indexed) && indexed < staleThreshold)
            staleEntries.Add(entry.Path);
    }
}
