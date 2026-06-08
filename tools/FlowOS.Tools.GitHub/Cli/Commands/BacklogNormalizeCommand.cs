using System.Text;
using System.Text.Json;
using FlowOS.Tools.GitHub.Cli.Report;
using FlowOS.Tools.GitHub.Config;
using FlowOS.Tools.GitHub.LocalRules;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Operations;
using FlowOS.Tools.GitHub.Repair.Models;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tools.GitHub.Cli.Commands;

internal static class BacklogNormalizeCommand
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    // Exit code semantics:
    //   0  = success (report generated, no drift errors — or --report-only mode)
    //   1  = tool/runtime failure (missing args, operation error)
    //   2  = drift errors or manual-only relations found (default and --strict modes only)
    //
    // --report-only : always exit 0 when report generation succeeds; drift findings are informational.
    //                 Intended for scheduled/report workflows where failing on drift is wrong.
    // --strict      : explicit name for the default behaviour (exit 2 on drift errors).
    //                 Intended for blocking validation workflows.
    // (no flag)     : same as --strict for backwards compatibility.
    public static async Task<int> ExecuteAsync(IServiceProvider provider, string[] args)
    {
        var config = provider.GetRequiredService<FlowOSGitHubConfig>();

        var owner = CommandHelper.Resolve(args, "--owner", config.Repository.Owner);
        var repo = CommandHelper.Resolve(args, "--repo", config.Repository.Name);
        var project = CommandHelper.Resolve(args, "--project", config.Project.Title);
        var backlogMap = CommandHelper.Resolve(args, "--backlog-map", config.Paths.BacklogMap, "scripts/github/backlog-map.flowos.json");
        var issueTemplates = CommandHelper.Resolve(args, "--issue-templates", config.Paths.IssueTemplates, ".github/ISSUE_TEMPLATE");
        var outDir = CommandHelper.Resolve(args, "--out", config.Paths.NormalizeOutput, ".tmp/flowos/backlog-normalization");

        var reportOnly = CommandHelper.HasFlag(args, "--report-only");
        var strict = CommandHelper.HasFlag(args, "--strict");
        var reportWriter = new CommandReportWriter("backlog normalize", CommandHelper.GetOption(args, "--report-out"));

        if (owner is null || repo is null)
        {
            Console.Error.WriteLine("Missing --owner and --repo. Provide via args or scripts/github/flowos-github.config.json.");
            await reportWriter.WriteAsync(1).ConfigureAwait(false);
            return 1;
        }

        var modeLabel = reportOnly ? "report-only (--report-only)" : strict ? "strict (--strict)" : "default";
        Console.WriteLine($"Backlog normalization [{modeLabel}]: {owner}/{repo}");

        var operation = provider.GetRequiredService<BacklogNormalizeOperation>();
        var result = await operation.ExecuteAsync(
            new BacklogNormalizeParams(
                new GitHubRepositoryRef(owner, repo),
                new LocalRulesReaderOptions
                {
                    IssueTemplatesDirectory = issueTemplates!,
                    BacklogMapPath = backlogMap!,
                },
                project,
                outDir!),
            CancellationToken.None).ConfigureAwait(false);

        if (result.IsFailure)
        {
            Console.Error.WriteLine("Backlog normalize failed: " + string.Join("; ", result.Errors));
            foreach (var e in result.Errors)
                reportWriter.AddError(e);
            await reportWriter.WriteAsync(1).ConfigureAwait(false);
            return 1;
        }

        var report = result.Value!;

        foreach (var warning in report.Warnings)
        {
            Console.WriteLine($"[WARN] {warning}");
            reportWriter.AddWarning(warning);
        }

        Console.WriteLine($"Drift:     {report.TotalDriftErrors} errors, {report.TotalDriftWarnings} warnings");
        Console.WriteLine($"Relations: {report.RelationSafeToApply} safe-to-apply, {report.RelationManualOnly} manual-only");

        Directory.CreateDirectory(outDir!);

        var summaryMdPath = Path.Combine(outDir!, "backlog-normalize-summary.md");
        var summaryJsonPath = Path.Combine(outDir!, "backlog-normalize-summary.json");

        await File.WriteAllTextAsync(summaryMdPath, RenderMarkdown(report)).ConfigureAwait(false);
        await File.WriteAllTextAsync(summaryJsonPath, JsonSerializer.Serialize(report, JsonOptions)).ConfigureAwait(false);

        Console.WriteLine($"Summary written to: {summaryMdPath}");
        Console.WriteLine($"JSON written to:    {summaryJsonPath}");
        Console.WriteLine();
        Console.WriteLine("This was a report-only run. No GitHub mutations were performed.");
        Console.WriteLine("To apply safe relation repairs: flowos-github relation repair --apply --confirm");

        reportWriter.AddArtifact(summaryMdPath);
        reportWriter.AddArtifact(summaryJsonPath);
        var exitCode = ComputeExitCode(report.TotalDriftErrors, report.RelationManualOnly, reportOnly);
        await reportWriter.WriteAsync(exitCode).ConfigureAwait(false);
        return exitCode;
    }

    // Internal for unit testing.
    internal static int ComputeExitCode(int totalDriftErrors, int relationManualOnly, bool reportOnly)
    {
        if (reportOnly) return 0;
        return totalDriftErrors > 0 || relationManualOnly > 0 ? 2 : 0;
    }

    private static string RenderMarkdown(BacklogNormalizeReport report)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# FlowOS Backlog Normalization Report");
        sb.AppendLine();
        sb.AppendLine($"**Generated:** {report.GeneratedAt}");
        sb.AppendLine($"**Repository:** {report.Owner}/{report.Repository}");
        sb.AppendLine($"**Mode:** Report-only (no mutations performed)");
        sb.AppendLine();

        sb.AppendLine("## Summary");
        sb.AppendLine();
        sb.AppendLine("| Area | Result |");
        sb.AppendLine("|------|--------|");
        sb.AppendLine($"| Drift errors | {report.TotalDriftErrors} |");
        sb.AppendLine($"| Drift warnings | {report.TotalDriftWarnings} |");
        sb.AppendLine($"| Relations safe to apply | {report.RelationSafeToApply} |");
        sb.AppendLine($"| Relations manual only | {report.RelationManualOnly} |");
        sb.AppendLine();

        if (report.Warnings.Count > 0)
        {
            sb.AppendLine("## Warnings");
            sb.AppendLine();
            foreach (var w in report.Warnings)
            {
                sb.AppendLine($"- {w}");
            }

            sb.AppendLine();
        }

        if (report.DriftReport is not null && report.DriftReport.Findings.Count > 0)
        {
            sb.AppendLine("## Drift Findings");
            sb.AppendLine();
            foreach (var finding in report.DriftReport.Findings.Take(20))
            {
                var issue = finding.IssueNumber.HasValue ? $" (#{finding.IssueNumber})" : string.Empty;
                sb.AppendLine($"- [{finding.Severity}] **{finding.Category}**{issue}: {finding.Message}");
            }

            if (report.DriftReport.Findings.Count > 20)
            {
                sb.AppendLine($"- *(and {report.DriftReport.Findings.Count - 20} more — see JSON report)*");
            }

            sb.AppendLine();
        }

        if (report.RelationRepairPlan is not null)
        {
            var plan = report.RelationRepairPlan;
            sb.AppendLine("## Relation Repair Plan");
            sb.AppendLine();

            var safeActions = plan.Actions.Where(a => a.Classification == RelationRepairClassification.SafeToApply).ToArray();
            var manualActions = plan.Actions.Where(a => a.Classification == RelationRepairClassification.ManualOnly).ToArray();

            if (safeActions.Length > 0)
            {
                sb.AppendLine("### Safe to Apply");
                sb.AppendLine();
                foreach (var action in safeActions)
                {
                    sb.AppendLine($"- Issue #{action.ChildIssueNumber}: {action.Reason}");
                    if (action.ProposedAddition is not null)
                    {
                        sb.AppendLine($"  - Would add: `{action.ProposedAddition}`");
                    }
                }

                sb.AppendLine();
                sb.AppendLine("To apply: `flowos-github relation repair --apply --confirm`");
                sb.AppendLine();
            }

            if (manualActions.Length > 0)
            {
                sb.AppendLine("### Manual Review Required");
                sb.AppendLine();
                foreach (var action in manualActions)
                {
                    sb.AppendLine($"- Issue #{action.ChildIssueNumber} ↔ #{action.ParentIssueNumber}: {action.Reason}");
                }

                sb.AppendLine();
            }
        }

        sb.AppendLine("---");
        sb.AppendLine("> **Note:** This is a read-only report. No mutations were performed.");

        return sb.ToString();
    }
}
