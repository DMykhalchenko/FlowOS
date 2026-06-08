using System.Text.Json;
using FlowOS.Tools.GitHub.Operations;
using FlowOS.Tools.GitHub.StateExport.Models;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tools.GitHub.Cli.Commands;

internal static class CapacityCalculateCommand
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
            Console.Error.WriteLine("Missing --snapshot <path>. Provide the path to a saved state export JSON.");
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

        var operation = provider.GetRequiredService<CalculateCapacityOperation>();
        var result = operation.Execute(new CalculateCapacityCommand(snapshot));

        if (result.IsFailure)
        {
            Console.Error.WriteLine("Capacity calculation failed: " + string.Join("; ", result.Errors));
            return 1;
        }

        var report = result.Value!;

        foreach (var warning in report.Warnings)
        {
            Console.WriteLine($"[WARN] Issue #{warning.IssueNumber}: {warning.Message}");
        }

        Console.WriteLine($"Available capacity: {report.TotalSizePoints} size points across {report.IssueCount} unplanned ready issues.");

        if (outPath is not null)
        {
            var outputDir = Path.GetDirectoryName(outPath);
            if (!string.IsNullOrWhiteSpace(outputDir))
                Directory.CreateDirectory(outputDir);

            await File.WriteAllTextAsync(outPath, JsonSerializer.Serialize(report, JsonOptions)).ConfigureAwait(false);
            Console.WriteLine($"Capacity report written to: {outPath}");
        }

        return 0;
    }
}
