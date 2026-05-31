using System.Text;
using System.Text.Json;
using FlowOS.Tools.GitHub.Config;
using FlowOS.Tools.GitHub.Milestone;
using FlowOS.Tools.GitHub.Models;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tools.GitHub.Cli.Commands;

internal static class MilestoneNormalizeCommand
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
        var roadmapPath = CommandHelper.Resolve(args, "--roadmap", config.Paths.MilestoneRoadmap, "scripts/github/milestones.flowos.json");
        var outDir = CommandHelper.Resolve(args, "--out", config.Paths.MilestoneNormalizeOutput, ".tmp/flowos/milestones");
        var apply = CommandHelper.HasFlag(args, "--apply");
        var confirm = CommandHelper.HasFlag(args, "--confirm");

        if (owner is null || repo is null)
        {
            Console.Error.WriteLine("Missing --owner and --repo. Provide via args or scripts/github/flowos-github.config.json.");
            return 1;
        }

        if (apply && !confirm)
        {
            Console.Error.WriteLine("--apply requires --confirm. Run with --apply --confirm to mutate GitHub milestones.");
            return 1;
        }

        var dryRun = !(apply && confirm);
        Console.WriteLine($"Milestone normalize ({(dryRun ? "dry-run" : "APPLY")}): {owner}/{repo}");

        if (!File.Exists(roadmapPath))
        {
            Console.WriteLine($"[WARN] Milestone roadmap not found: {roadmapPath}");
            Console.WriteLine("Create a milestones.flowos.json file to define expected milestones.");
            Console.WriteLine("Listing GitHub milestones only.");
        }

        var operation = provider.GetRequiredService<MilestoneNormalizeOperation>();
        var result = await operation.ExecuteAsync(
            new MilestoneNormalizeParams(
                new GitHubRepositoryRef(owner, repo),
                roadmapPath!,
                outDir!,
                apply,
                confirm),
            CancellationToken.None
        ).ConfigureAwait(false);

        if (result.IsFailure)
        {
            Console.Error.WriteLine("Milestone normalize failed: " + string.Join("; ", result.Errors));
            return 1;
        }

        var report = result.Value!;

        Console.WriteLine();
        Console.WriteLine($"SafeToApply:         {report.SafeToApplyCount}");
        Console.WriteLine($"RequiresConfirmation: {report.RequiresConfirmationCount}");
        Console.WriteLine($"ManualOnly:          {report.ManualOnlyCount}");
        Console.WriteLine($"Info (GitHub-only):  {report.InfoCount}");
        Console.WriteLine();

        foreach (var action in report.Actions)
        {
            var prefix = action.Classification switch
            {
                MilestoneNormalizationClassification.SafeToApply => "[SAFE]   ",
                MilestoneNormalizationClassification.RequiresConfirmation => "[CONFIRM]",
                MilestoneNormalizationClassification.ManualOnly => "[MANUAL] ",
                MilestoneNormalizationClassification.Info => "[INFO]   ",
                _ => "         "
            };
            Console.WriteLine($"  {prefix} {action.Title}: {action.Reason}");
        }

        Directory.CreateDirectory(outDir!);
        var mdPath = Path.Combine(outDir!, "milestone-normalize.md");
        var jsonPath = Path.Combine(outDir!, "milestone-normalize.json");

        await File.WriteAllTextAsync(mdPath, RenderMarkdown(report)).ConfigureAwait(false);
        await File.WriteAllTextAsync(jsonPath, JsonSerializer.Serialize(report, JsonOptions)).ConfigureAwait(false);

        Console.WriteLine();
        Console.WriteLine($"Report written to: {mdPath}");
        Console.WriteLine($"JSON written to:   {jsonPath}");

        if (dryRun && (report.SafeToApplyCount > 0 || report.RequiresConfirmationCount > 0))
        {
            Console.WriteLine();
            Console.WriteLine("Dry-run complete. To apply safe changes: flowos-github milestone normalize --apply --confirm");
        }

        return report.ManualOnlyCount > 0 ? 2 : 0;
    }

    private static string RenderMarkdown(MilestoneNormalizeReport report)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# FlowOS Milestone Normalization Report");
        sb.AppendLine();
        sb.AppendLine($"**Generated:** {report.GeneratedAt:O}");
        sb.AppendLine($"**Repository:** {report.Repository}");
        sb.AppendLine($"**Mode:** {(report.DryRun ? "Dry-run (no mutations)" : "Applied")}");
        sb.AppendLine();
        sb.AppendLine("## Summary");
        sb.AppendLine();
        sb.AppendLine("| Classification | Count |");
        sb.AppendLine("|---------------|-------|");
        sb.AppendLine($"| SafeToApply | {report.SafeToApplyCount} |");
        sb.AppendLine($"| RequiresConfirmation | {report.RequiresConfirmationCount} |");
        sb.AppendLine($"| ManualOnly | {report.ManualOnlyCount} |");
        sb.AppendLine($"| Info (GitHub-only) | {report.InfoCount} |");
        sb.AppendLine();

        if (report.Actions.Count == 0)
        {
            sb.AppendLine("No milestone actions required — all milestones match configuration.");
            return sb.ToString();
        }

        sb.AppendLine("## Actions");
        sb.AppendLine();

        var groups = report.Actions.GroupBy(a => a.Classification);
        foreach (var group in groups.OrderBy(g => g.Key))
        {
            sb.AppendLine($"### {group.Key}");
            sb.AppendLine();
            foreach (var action in group)
            {
                var ghRef = action.GitHubNumber.HasValue ? $" (GitHub #{action.GitHubNumber})" : string.Empty;
                sb.AppendLine($"- **{action.Title}**{ghRef}: {action.Reason}");
            }

            sb.AppendLine();
        }

        if (report.DryRun)
        {
            sb.AppendLine("---");
            sb.AppendLine("> **Note:** This is a dry-run report. No mutations were performed.");
            sb.AppendLine("> To apply: `flowos-github milestone normalize --apply --confirm`");
        }

        return sb.ToString();
    }
}
