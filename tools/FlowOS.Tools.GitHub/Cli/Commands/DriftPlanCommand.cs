using System.Text;
using System.Text.Json;
using FlowOS.Tools.GitHub.Config;
using FlowOS.Tools.GitHub.Drift.Models;
using FlowOS.Tools.GitHub.Operations;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tools.GitHub.Cli.Commands;

internal static class DriftPlanCommand
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static async Task<int> ExecuteAsync(IServiceProvider provider, string[] args)
    {
        var config = provider.GetRequiredService<FlowOSGitHubConfig>();

        var driftPath = CommandHelper.Resolve(args, "--drift", config.Paths.DriftJsonOutput);
        var outPath = CommandHelper.Resolve(args, "--out", config.Paths.DriftPlanOutput);

        if (driftPath is null)
        {
            Console.Error.WriteLine("Missing --drift path. Provide via args or scripts/github/flowos-github.config.json (paths.driftJsonOutput).");
            return 1;
        }

        if (!File.Exists(driftPath))
        {
            Console.Error.WriteLine($"Drift report not found: {driftPath}");
            return 1;
        }

        FlowOSDriftReport driftReport;
        try
        {
            var json = await File.ReadAllTextAsync(driftPath).ConfigureAwait(false);
            driftReport = JsonSerializer.Deserialize<FlowOSDriftReport>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                ?? throw new InvalidDataException("Drift report deserialized as null.");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Failed to read drift report: {ex.Message}");
            return 1;
        }

        var operation = provider.GetRequiredService<PlanDriftApplyOperation>();
        var result = await operation.ExecuteAsync(new PlanDriftApplyCommand(driftReport, outPath), CancellationToken.None).ConfigureAwait(false);

        if (result.IsFailure)
        {
            Console.Error.WriteLine("Plan generation failed: " + string.Join("; ", result.Errors));
            return 1;
        }

        var plan = result.Value!;

        Console.WriteLine($"Apply plan: {plan.SafeToApplyCount} safe, {plan.RequiresConfirmationCount} confirm, {plan.ManualOnlyCount} manual, {plan.UnsupportedCount} unsupported.");

        if (outPath is not null)
        {
            var dir = Path.GetDirectoryName(outPath);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var md = RenderMarkdown(plan);
            await File.WriteAllTextAsync(outPath, md).ConfigureAwait(false);
            Console.WriteLine($"Apply plan written to: {outPath}");
        }

        return 0;
    }

    private static string RenderMarkdown(FlowOSDriftApplyPlan plan)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# FlowOS Drift Apply Plan");
        sb.AppendLine();
        sb.AppendLine($"**Generated:** {plan.GeneratedAt}");
        sb.AppendLine();
        sb.AppendLine("## Classification Summary");
        sb.AppendLine();
        sb.AppendLine($"| Classification | Count |");
        sb.AppendLine($"|----------------|-------|");
        sb.AppendLine($"| SafeToApply | {plan.SafeToApplyCount} |");
        sb.AppendLine($"| RequiresConfirmation | {plan.RequiresConfirmationCount} |");
        sb.AppendLine($"| ManualOnly | {plan.ManualOnlyCount} |");
        sb.AppendLine($"| Unsupported | {plan.UnsupportedCount} |");
        sb.AppendLine();

        foreach (var classification in Enum.GetValues<FlowOSDriftApplyClassification>())
        {
            var grouped = plan.Actions.Where(a => a.Classification == classification).ToArray();
            if (grouped.Length == 0)
            {
                continue;
            }

            sb.AppendLine($"## {classification}");
            sb.AppendLine();
            foreach (var action in grouped)
            {
                var issueRef = action.IssueNumber.HasValue ? $" (#{action.IssueNumber})" : string.Empty;
                sb.AppendLine($"- **{action.Category}**{issueRef}: {action.Description}");
                if (action.ClassificationReason is not null)
                {
                    sb.AppendLine($"  - Reason: {action.ClassificationReason}");
                }
            }

            sb.AppendLine();
        }

        sb.AppendLine("> **Note:** This plan is read-only. No mutations have been performed.");
        sb.AppendLine("> Run `flowos-github drift detect` first, then review this plan before applying.");

        return sb.ToString();
    }
}
