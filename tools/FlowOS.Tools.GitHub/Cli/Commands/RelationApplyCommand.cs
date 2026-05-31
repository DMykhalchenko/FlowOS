using System.Text.Json;
using FlowOS.Tools.GitHub.Config;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Operations;
using FlowOS.Tools.GitHub.Repair.Models;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tools.GitHub.Cli.Commands;

internal static class RelationApplyCommand
{
    private static readonly JsonSerializerOptions ReadOptions = new() { PropertyNameCaseInsensitive = true };

    public static async Task<int> ExecuteAsync(IServiceProvider provider, string[] args)
    {
        var config = provider.GetRequiredService<FlowOSGitHubConfig>();

        var owner = CommandHelper.Resolve(args, "--owner", config.Repository.Owner);
        var repo = CommandHelper.Resolve(args, "--repo", config.Repository.Name);
        var planPath = CommandHelper.Resolve(args, "--plan", config.Paths.RelationRepairOutput);
        var dryRun = !CommandHelper.HasFlag(args, "--confirm");

        if (owner is null || repo is null)
        {
            Console.Error.WriteLine("Missing --owner and --repo. Provide via args or scripts/github/flowos-github.config.json.");
            return 1;
        }

        if (planPath is null || !File.Exists(planPath))
        {
            Console.Error.WriteLine($"Repair plan not found: {planPath ?? "(not specified)"}. Run 'flowos-github relation repair' first.");
            return 1;
        }

        RelationRepairPlan plan;
        try
        {
            var json = await File.ReadAllTextAsync(planPath).ConfigureAwait(false);
            plan = JsonSerializer.Deserialize<RelationRepairPlan>(json, ReadOptions)
                ?? throw new InvalidDataException("Plan deserialized as null.");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Failed to read repair plan: {ex.Message}");
            return 1;
        }

        if (dryRun)
        {
            Console.WriteLine($"[DRY-RUN] Would apply {plan.SafeToApplyCount} safe relation(s) from: {planPath}");
            Console.WriteLine("  Add --confirm to execute.");
            foreach (var action in plan.Actions.Where(a => a.Classification == RelationRepairClassification.SafeToApply))
            {
                Console.WriteLine($"  Would add to #{action.ChildIssueNumber}: {action.ProposedAddition}");
            }

            return 0;
        }

        var applyOp = provider.GetRequiredService<ApplyRelationRepairOperation>();
        var result = await applyOp.ExecuteAsync(
            new ApplyRelationRepairCommand(new GitHubRepositoryRef(owner, repo), plan, DryRun: false),
            CancellationToken.None).ConfigureAwait(false);

        if (result.IsFailure)
        {
            Console.Error.WriteLine("Relation apply failed: " + string.Join("; ", result.Errors));
            return 1;
        }

        var evidence = result.Value!;
        Console.WriteLine($"Relation apply complete: {evidence.AppliedCount} applied, {evidence.SkippedCount} skipped.");
        foreach (var item in evidence.Items)
        {
            Console.WriteLine($"  #{item.ChildIssueNumber} → #{item.ParentIssueNumber}: {item.Outcome}");
        }

        return 0;
    }
}
