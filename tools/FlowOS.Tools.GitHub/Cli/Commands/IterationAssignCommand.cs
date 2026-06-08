using System.Text.Json;
using FlowOS.Tools.GitHub.Defaults;
using FlowOS.Tools.GitHub.Operations;
using FlowOS.Tools.GitHub.StateExport.Models;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tools.GitHub.Cli.Commands;

internal static class IterationAssignCommand
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    // Embedded defaults for FlowOS Roadmap — avoids a live API resolution call.
    private static readonly string DefaultProjectNodeId = "PVT_kwHOARWNhc4BZKQ8";
    private static readonly string DefaultTargetMilestoneFieldId = "PVTF_lAHOARWNhc4BZKQ8zhULA90";

    public static async Task<int> ExecuteAsync(IServiceProvider provider, string[] args)
    {
        var snapshotPath = CommandHelper.Resolve(args, "--snapshot", null);
        var capacityStr  = CommandHelper.Resolve(args, "--capacity", null);
        var milestone    = CommandHelper.Resolve(args, "--milestone", null);
        var projectId    = CommandHelper.Resolve(args, "--project-id", DefaultProjectNodeId);
        var fieldId      = CommandHelper.Resolve(args, "--field-id", DefaultTargetMilestoneFieldId);
        var outPath      = CommandHelper.Resolve(args, "--out", null);
        var confirm      = args.Contains("--confirm", StringComparer.OrdinalIgnoreCase);

        if (snapshotPath is null || milestone is null)
        {
            Console.Error.WriteLine("Missing required args. Usage: iteration assign --snapshot <path> --capacity <N> --milestone <name> [--confirm]");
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

        var assignOp = provider.GetRequiredService<AssignIterationOperation>();
        var assignResult = await assignOp.ExecuteAsync(
            new AssignIterationCommand(planResult.Value!, snapshot, milestone, projectId!, fieldId!, confirm),
            CancellationToken.None).ConfigureAwait(false);

        if (assignResult.IsFailure)
        {
            Console.Error.WriteLine("Assign iteration failed: " + string.Join("; ", assignResult.Errors));
            return 1;
        }

        var result = assignResult.Value!;

        if (result.DryRun)
            Console.WriteLine($"[DRY RUN] Would assign {result.Skipped} issues to milestone '{result.Milestone}'. Pass --confirm to apply.");
        else
            Console.WriteLine($"Assigned {result.Assigned} issues to '{result.Milestone}'. Skipped: {result.Skipped}. Failed: {result.Failed}.");

        foreach (var entry in result.Entries.Where(e => e.Status is "Failed" or "Skipped"))
        {
            Console.WriteLine($"  [WARN] #{entry.IssueNumber} {entry.Status}: {entry.Reason}");
        }

        if (outPath is not null)
        {
            var outputDir = Path.GetDirectoryName(outPath);
            if (!string.IsNullOrWhiteSpace(outputDir))
                Directory.CreateDirectory(outputDir);

            await File.WriteAllTextAsync(outPath, JsonSerializer.Serialize(result, JsonOptions)).ConfigureAwait(false);
            Console.WriteLine($"Assignment result written to: {outPath}");
        }

        return result.Failed > 0 ? 1 : 0;
    }
}
