using System.Text.Json;
using FlowOS.Tools.GitHub.Operations;
using FlowOS.Tools.GitHub.StateExport.Models;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tools.GitHub.Cli.Commands;

internal static class IterationPlanCommand
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static async Task<int> ExecuteAsync(IServiceProvider provider, string[] args)
    {
        var snapshotPath = CommandHelper.Resolve(args, "--snapshot", null);
        var capacityStr  = CommandHelper.Resolve(args, "--capacity", null);
        var outPath      = CommandHelper.Resolve(args, "--out", null);

        if (snapshotPath is null)
        {
            Console.Error.WriteLine("Missing --snapshot <path>.");
            return 1;
        }

        if (!int.TryParse(capacityStr, out var capacity) || capacity < 0)
        {
            Console.Error.WriteLine("Missing or invalid --capacity <N>. Provide a non-negative integer (size points).");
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

        var candidateOp = provider.GetRequiredService<EvaluateIterationCandidatesOperation>();
        var candidateResult = candidateOp.Execute(new EvaluateIterationCandidatesCommand(snapshot));
        if (candidateResult.IsFailure)
        {
            Console.Error.WriteLine("Candidate evaluation failed: " + string.Join("; ", candidateResult.Errors));
            return 1;
        }

        var planOp = provider.GetRequiredService<GenerateIterationPlanOperation>();
        var planResult = planOp.Execute(new GenerateIterationPlanCommand(candidateResult.Value!, capacity));
        if (planResult.IsFailure)
        {
            Console.Error.WriteLine("Plan generation failed: " + string.Join("; ", planResult.Errors));
            return 1;
        }

        var plan = planResult.Value!;

        Console.WriteLine($"Iteration plan — capacity: {capacity}pt, selected: {plan.TotalSelectedPoints}pt ({plan.Selected.Count} issues), overflow: {plan.Overflow.Count} issues");
        Console.WriteLine();
        Console.WriteLine("Selected:");
        foreach (var c in plan.Selected)
        {
            var sizeMark = c.SizeMissing ? "?" : string.Empty;
            Console.WriteLine($"  #{c.IssueNumber} [P{c.Priority}] {c.SizePoints}{sizeMark}pt — {c.Title}");
        }

        if (plan.Overflow.Count > 0)
        {
            Console.WriteLine();
            Console.WriteLine("Overflow (exceeds capacity):");
            foreach (var c in plan.Overflow)
            {
                var sizeMark = c.SizeMissing ? "?" : string.Empty;
                Console.WriteLine($"  #{c.IssueNumber} [P{c.Priority}] {c.SizePoints}{sizeMark}pt — {c.Title}");
            }
        }

        if (outPath is not null)
        {
            var outputDir = Path.GetDirectoryName(outPath);
            if (!string.IsNullOrWhiteSpace(outputDir))
                Directory.CreateDirectory(outputDir);

            await File.WriteAllTextAsync(outPath, JsonSerializer.Serialize(plan, JsonOptions)).ConfigureAwait(false);
            Console.WriteLine($"Plan written to: {outPath}");
        }

        return 0;
    }
}
