using System.Text;
using System.Text.Json;
using FlowOS.Tools.GitHub.Config;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Operations;
using FlowOS.Tools.GitHub.Repair.Models;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tools.GitHub.Cli.Commands;

internal static class RelationRepairCommand
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static async Task<int> ExecuteAsync(IServiceProvider provider, string[] args)
    {
        var config = provider.GetRequiredService<FlowOSGitHubConfig>();

        var owner = CommandHelper.Resolve(args, "--owner", config.Repository.Owner);
        var repo = CommandHelper.Resolve(args, "--repo", config.Repository.Name);
        var backlogMap = CommandHelper.Resolve(args, "--backlog-map", config.Paths.BacklogMap, "scripts/github/backlog-map.flowos.json");
        var outJson = CommandHelper.Resolve(args, "--out", config.Paths.RelationRepairOutput);
        var apply = CommandHelper.HasFlag(args, "--apply");
        var confirm = CommandHelper.HasFlag(args, "--confirm");

        if (owner is null || repo is null)
        {
            Console.Error.WriteLine("Missing --owner and --repo. Provide via args or scripts/github/flowos-github.config.json.");
            return 1;
        }

        var planOp = provider.GetRequiredService<RepairRelationPlanOperation>();
        var planResult = await planOp.ExecuteAsync(
            new RepairRelationPlanCommand(new GitHubRepositoryRef(owner, repo), backlogMap!),
            CancellationToken.None).ConfigureAwait(false);

        if (planResult.IsFailure)
        {
            Console.Error.WriteLine("Relation repair plan failed: " + string.Join("; ", planResult.Errors));
            return 1;
        }

        var plan = planResult.Value!;
        foreach (var warning in plan.Warnings)
        {
            Console.WriteLine($"[WARN] {warning}");
        }

        Console.WriteLine($"Relation repair plan: {plan.SafeToApplyCount} safe, {plan.ManualOnlyCount} manual, {plan.AlreadyPresentCount} present, {plan.SkippedCount} skipped.");

        if (outJson is not null)
        {
            EnsureDirectory(outJson);
            await File.WriteAllTextAsync(outJson, JsonSerializer.Serialize(plan, JsonOptions)).ConfigureAwait(false);
            Console.WriteLine($"Repair plan written to: {outJson}");
        }

        if (!apply)
        {
            if (plan.SafeToApplyCount > 0)
            {
                Console.WriteLine($"  {plan.SafeToApplyCount} action(s) can be applied. Run with --apply --confirm to execute.");
            }

            return plan.ManualOnlyCount > 0 ? 2 : 0;
        }

        if (!confirm)
        {
            Console.Error.WriteLine("--apply requires --confirm to execute mutations. This prevents accidental body edits.");
            Console.Error.WriteLine("Re-run with: relation repair --apply --confirm");
            return 1;
        }

        var applyOp = provider.GetRequiredService<ApplyRelationRepairOperation>();
        var applyResult = await applyOp.ExecuteAsync(
            new ApplyRelationRepairCommand(new GitHubRepositoryRef(owner, repo), plan, DryRun: false),
            CancellationToken.None).ConfigureAwait(false);

        if (applyResult.IsFailure)
        {
            Console.Error.WriteLine("Relation repair apply failed: " + string.Join("; ", applyResult.Errors));
            return 1;
        }

        var evidence = applyResult.Value!;
        Console.WriteLine($"Applied: {evidence.AppliedCount}, Skipped: {evidence.SkippedCount}");
        foreach (var item in evidence.Items)
        {
            Console.WriteLine($"  #{item.ChildIssueNumber} → #{item.ParentIssueNumber}: {item.Outcome}");
        }

        if (outJson is not null)
        {
            var withEvidence = plan with { Warnings = new List<string>(plan.Warnings) { $"Applied {evidence.AppliedCount} action(s)." } };
            await File.WriteAllTextAsync(outJson, JsonSerializer.Serialize(withEvidence, JsonOptions)).ConfigureAwait(false);
        }

        return 0;
    }

    private static void EnsureDirectory(string filePath)
    {
        var dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
        }
    }
}
