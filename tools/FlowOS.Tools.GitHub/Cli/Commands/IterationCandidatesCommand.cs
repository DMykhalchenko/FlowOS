using System.Text.Json;
using FlowOS.Tools.GitHub.Operations;
using FlowOS.Tools.GitHub.StateExport.Models;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tools.GitHub.Cli.Commands;

internal static class IterationCandidatesCommand
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static async Task<int> ExecuteAsync(IServiceProvider provider, string[] args)
    {
        var snapshotPath = CommandHelper.Resolve(args, "--snapshot", null);
        var outPath = CommandHelper.Resolve(args, "--out", null);

        if (snapshotPath is null)
        {
            Console.Error.WriteLine("Missing --snapshot <path>.");
            return 1;
        }

        if (!File.Exists(snapshotPath))
        {
            Console.Error.WriteLine($"Snapshot file not found: {snapshotPath}");
            return 1;
        }

        FlowOSGitHubStateSnapshot snapshot;
        try
        {
            var json = await File.ReadAllTextAsync(snapshotPath).ConfigureAwait(false);
            snapshot = JsonSerializer.Deserialize<FlowOSGitHubStateSnapshot>(json, JsonOptions)
                ?? throw new InvalidOperationException("Snapshot deserialized to null.");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Failed to read snapshot: {ex.Message}");
            return 1;
        }

        var operation = provider.GetRequiredService<EvaluateIterationCandidatesOperation>();
        var result = operation.Execute(new EvaluateIterationCandidatesCommand(snapshot));

        if (result.IsFailure)
        {
            Console.Error.WriteLine("Candidate evaluation failed: " + string.Join("; ", result.Errors));
            return 1;
        }

        var candidates = result.Value!;
        Console.WriteLine($"Iteration candidates: {candidates.Count}");

        foreach (var c in candidates)
        {
            var sizeMark = c.SizeMissing ? "?" : string.Empty;
            Console.WriteLine($"  #{c.IssueNumber} [P{c.Priority}] {c.SizePoints}{sizeMark}pt — {c.Title}");
        }

        if (outPath is not null)
        {
            var outputDir = Path.GetDirectoryName(outPath);
            if (!string.IsNullOrWhiteSpace(outputDir))
                Directory.CreateDirectory(outputDir);

            await File.WriteAllTextAsync(outPath, JsonSerializer.Serialize(candidates, JsonOptions)).ConfigureAwait(false);
            Console.WriteLine($"Candidates written to: {outPath}");
        }

        return 0;
    }
}
