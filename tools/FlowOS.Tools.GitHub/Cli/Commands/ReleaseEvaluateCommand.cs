using System.Text.Json;
using FlowOS.Tools.GitHub.Drift.Models;
using FlowOS.Tools.GitHub.Delivery.Models;
using FlowOS.Tools.GitHub.Operations;
using FlowOS.Tools.GitHub.StateExport.Models;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tools.GitHub.Cli.Commands;

internal static class ReleaseEvaluateCommand
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static async Task<int> ExecuteAsync(IServiceProvider provider, string[] args)
    {
        var snapshotPath = CommandHelper.Resolve(args, "--snapshot", null);
        var milestone    = CommandHelper.Resolve(args, "--milestone", null);
        var driftPath    = CommandHelper.Resolve(args, "--drift", null);
        var outPath      = CommandHelper.Resolve(args, "--out", null);

        if (snapshotPath is null || milestone is null)
        {
            Console.Error.WriteLine("Missing required args. Usage: release evaluate --snapshot <path> --milestone <name> [--drift <path>] [--out <path>]");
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

        FlowOSDriftReport? driftReport = null;
        if (driftPath is not null)
        {
            if (!File.Exists(driftPath))
            {
                Console.Error.WriteLine($"Drift report file not found: {driftPath}");
                return 1;
            }

            try
            {
                var json = await File.ReadAllTextAsync(driftPath).ConfigureAwait(false);
                driftReport = JsonSerializer.Deserialize<FlowOSDriftReport>(json, JsonOptions);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Failed to read drift report: {ex.Message}");
                return 1;
            }
        }

        var operation = provider.GetRequiredService<EvaluateReleaseReadinessOperation>();
        var result = operation.Execute(new EvaluateReleaseReadinessCommand(snapshot, milestone, driftReport));

        if (result.IsFailure)
        {
            Console.Error.WriteLine("Release readiness evaluation failed: " + string.Join("; ", result.Errors));
            return 1;
        }

        var report = result.Value!;

        Console.WriteLine($"Release readiness: {report.Milestone}");
        Console.WriteLine($"Verdict: {report.Verdict}");
        Console.WriteLine();

        foreach (var gate in report.Gates)
        {
            var icon = gate.Passed ? "✓" : "✗";
            Console.WriteLine($"  {icon} {gate.Gate}: {gate.Description}");
        }

        if (report.BlockingItems.Count > 0)
        {
            Console.WriteLine();
            Console.WriteLine("Blocking:");
            foreach (var item in report.BlockingItems)
            {
                var prefix = item.IssueNumber.HasValue ? $"  #{item.IssueNumber}" : "  ";
                Console.WriteLine($"{prefix} [{item.Category}] {item.Detail}");
            }
        }

        if (report.WarningItems.Count > 0)
        {
            Console.WriteLine();
            Console.WriteLine("Warnings:");
            foreach (var item in report.WarningItems)
            {
                var prefix = item.IssueNumber.HasValue ? $"  #{item.IssueNumber}" : "  ";
                Console.WriteLine($"{prefix} [{item.Category}] {item.Detail}");
            }
        }

        if (outPath is not null)
        {
            var outputDir = Path.GetDirectoryName(outPath);
            if (!string.IsNullOrWhiteSpace(outputDir))
                Directory.CreateDirectory(outputDir);

            await File.WriteAllTextAsync(outPath, JsonSerializer.Serialize(report, JsonOptions)).ConfigureAwait(false);
            Console.WriteLine($"Report written to: {outPath}");
        }

        return report.Verdict == ReleaseVerdict.NotReady ? 1 : 0;
    }
}
