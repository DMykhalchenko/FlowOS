using System.Text.Json;
using FlowOS.Tools.GitHub.Config;
using FlowOS.Tools.GitHub.Delivery.Models;
using FlowOS.Tools.GitHub.Operations;
using FlowOS.Tools.GitHub.StateExport.Models;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tools.GitHub.Cli.Commands;

internal static class IterationCreateCommand
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private static readonly string DefaultProjectNodeId = "PVT_kwHOARWNhc4BZKQ8";
    private static readonly string DefaultTargetMilestoneFieldId = "PVTF_lAHOARWNhc4BZKQ8zhULA90";

    public static async Task<int> ExecuteAsync(IServiceProvider provider, string[] args)
    {
        var config = provider.GetRequiredService<FlowOSGitHubConfig>();

        var snapshotPath = CommandHelper.Resolve(args, "--snapshot", config.Paths.StateOutput);
        var capacityStr  = CommandHelper.Resolve(args, "--capacity", null);
        var milestone    = CommandHelper.Resolve(args, "--milestone", null);
        var start        = CommandHelper.Resolve(args, "--start", null);
        var end          = CommandHelper.Resolve(args, "--end", null);
        var projectId    = CommandHelper.Resolve(args, "--project-id", DefaultProjectNodeId);
        var fieldId      = CommandHelper.Resolve(args, "--field-id", DefaultTargetMilestoneFieldId);
        var dryRun       = CommandHelper.HasFlag(args, "--dry-run");
        var confirm      = CommandHelper.HasFlag(args, "--confirm");

        if (snapshotPath is null || milestone is null)
        {
            Console.Error.WriteLine("Missing required args. Usage: iteration create --snapshot <path> --capacity <N> --milestone <name> [--start <date>] [--end <date>] [--dry-run | --confirm]");
            return 1;
        }

        if (!int.TryParse(capacityStr, out var capacity) || capacity < 0)
        {
            Console.Error.WriteLine("Missing or invalid --capacity <N>.");
            return 1;
        }

        if (!dryRun && !confirm)
        {
            Console.Error.WriteLine("Refusing to assign without --confirm. Use --dry-run to preview.");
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
        var selectedNumbers = plan.Selected.Select(c => c.IssueNumber).ToArray();

        Console.WriteLine($"Iteration create — milestone: '{milestone}', capacity: {capacity}pt, selected: {plan.TotalSelectedPoints}pt ({plan.Selected.Count} issues)");
        Console.WriteLine();
        Console.WriteLine("Selected:");
        foreach (var c in plan.Selected)
        {
            var sizeMark = c.SizeMissing ? "?" : string.Empty;
            Console.WriteLine($"  #{c.IssueNumber} [P{c.Priority}] {c.SizePoints}{sizeMark}pt — {c.Title}");
        }

        var manifest = new IterationManifest
        {
            Milestone  = milestone,
            Capacity   = capacity,
            Start      = start,
            End        = end,
            CreatedAt  = DateTimeOffset.UtcNow.ToString("o"),
            Issues     = selectedNumbers,
        };

        var slug = milestone.ToLowerInvariant()
            .Replace(" ", "-")
            .Replace("/", "-");
        var manifestDir  = Path.Combine(config.Paths.OutputRoot, "iterations");
        var manifestPath = Path.Combine(manifestDir, $"{slug}.json");

        if (dryRun)
        {
            Console.WriteLine();
            Console.WriteLine($"[DRY RUN] Would write manifest to: {manifestPath}");
            Console.WriteLine(JsonSerializer.Serialize(manifest, JsonOptions));
            return 0;
        }

        // Assign Target Milestone project field
        var assignOp = provider.GetRequiredService<AssignIterationOperation>();
        var assignResult = await assignOp.ExecuteAsync(
            new AssignIterationCommand(plan, snapshot, milestone, projectId!, fieldId!, Confirm: true),
            CancellationToken.None).ConfigureAwait(false);

        if (assignResult.IsFailure)
        {
            Console.Error.WriteLine("Assign iteration failed: " + string.Join("; ", assignResult.Errors));
            return 1;
        }

        var assignSummary = assignResult.Value!;
        Console.WriteLine($"Assigned {assignSummary.Assigned} issues to '{milestone}'. Skipped: {assignSummary.Skipped}. Failed: {assignSummary.Failed}.");

        Directory.CreateDirectory(manifestDir);
        await File.WriteAllTextAsync(manifestPath, JsonSerializer.Serialize(manifest, JsonOptions)).ConfigureAwait(false);
        Console.WriteLine($"Manifest written to: {manifestPath}");

        return assignSummary.Failed > 0 ? 1 : 0;
    }
}
