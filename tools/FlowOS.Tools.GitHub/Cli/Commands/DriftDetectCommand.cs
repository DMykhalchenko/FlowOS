using System.Text;
using System.Text.Json;
using FlowOS.Tools.GitHub.Cli.Report;
using FlowOS.Tools.GitHub.Config;
using FlowOS.Tools.GitHub.Drift.Models;
using FlowOS.Tools.GitHub.LocalRules;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Operations;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tools.GitHub.Cli.Commands;

internal static class DriftDetectCommand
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
        var issueTemplates = CommandHelper.Resolve(args, "--issue-templates", config.Paths.IssueTemplates, ".github/ISSUE_TEMPLATE");
        var project = CommandHelper.Resolve(args, "--project", config.Project.Title);
        var outMd = CommandHelper.Resolve(args, "--out", config.Paths.DriftOutput);
        var outJson = CommandHelper.Resolve(args, "--json-out", config.Paths.DriftJsonOutput);
        var reportWriter = new CommandReportWriter("drift detect", CommandHelper.GetOption(args, "--report-out"));

        if (owner is null || repo is null)
        {
            Console.Error.WriteLine("Missing --owner and --repo. Provide via args or scripts/github/flowos-github.config.json.");
            await reportWriter.WriteAsync(1).ConfigureAwait(false);
            return 1;
        }

        var operation = provider.GetRequiredService<DetectBacklogDriftOperation>();
        var command = new DetectBacklogDriftCommand(
            new GitHubRepositoryRef(owner, repo),
            new LocalRulesReaderOptions
            {
                IssueTemplatesDirectory = issueTemplates!,
                BacklogMapPath = backlogMap!,
            },
            project,
            outMd,
            outJson);

        var result = await operation.ExecuteAsync(command, CancellationToken.None).ConfigureAwait(false);

        if (result.IsFailure)
        {
            Console.Error.WriteLine("Drift detection failed: " + string.Join("; ", result.Errors));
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

        Console.WriteLine($"Drift detection complete: {report.ErrorCount} errors, {report.WarningCount} warnings, {report.InfoCount} info.");

        if (FlowOS.Tools.GitHub.Cli.Report.SpectreReportRenderer.Enabled && report.Findings.Count > 0)
        {
            static (string, string) Row(FlowOS.Tools.GitHub.Drift.Models.FlowOSDriftFinding f)
                => (f.IssueNumber.HasValue ? $"#{f.IssueNumber}" : f.Category.ToString(), f.Message);

            FlowOS.Tools.GitHub.Cli.Report.SpectreReportRenderer.Findings("Errors",
                FlowOS.Tools.GitHub.Cli.Report.ReportSeverity.Critical,
                report.Findings.Where(f => f.Severity == FlowOSDriftSeverity.Error).Select(Row).ToList());
            FlowOS.Tools.GitHub.Cli.Report.SpectreReportRenderer.Findings("Warnings",
                FlowOS.Tools.GitHub.Cli.Report.ReportSeverity.Warning,
                report.Findings.Where(f => f.Severity == FlowOSDriftSeverity.Warning).Select(Row).ToList());
            FlowOS.Tools.GitHub.Cli.Report.SpectreReportRenderer.Findings("Info",
                FlowOS.Tools.GitHub.Cli.Report.ReportSeverity.Info,
                report.Findings.Where(f => f.Severity == FlowOSDriftSeverity.Info).Select(Row).ToList());
        }

        foreach (var finding in report.Findings)
        {
            var target = finding.IssueNumber.HasValue ? $"#{finding.IssueNumber}" : null;
            if (finding.Severity == FlowOSDriftSeverity.Error)
                reportWriter.AddError(finding.Message, code: finding.Category.ToString(), target: target);
            else if (finding.Severity == FlowOSDriftSeverity.Warning)
                reportWriter.AddWarning(finding.Message, code: finding.Category.ToString(), target: target);
            else
                reportWriter.AddInfo(finding.Message, code: finding.Category.ToString(), target: target);
        }

        reportWriter.SetProcessed(report.Findings.Count);

        if (outJson is not null)
        {
            EnsureDirectory(outJson);
            var json = JsonSerializer.Serialize(report, JsonOptions);
            await File.WriteAllTextAsync(outJson, json).ConfigureAwait(false);
            Console.WriteLine($"JSON report: {outJson}");
            reportWriter.AddArtifact(outJson);
        }

        if (outMd is not null)
        {
            EnsureDirectory(outMd);
            var md = RenderMarkdown(report);
            await File.WriteAllTextAsync(outMd, md).ConfigureAwait(false);
            Console.WriteLine($"Markdown report: {outMd}");
            reportWriter.AddArtifact(outMd);
        }

        var exitCode = report.ErrorCount > 0 ? 2 : 0;
        await reportWriter.WriteAsync(exitCode).ConfigureAwait(false);
        return exitCode;
    }

    private static void EnsureDirectory(string filePath)
    {
        var dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
        }
    }

    private static string RenderMarkdown(FlowOSDriftReport report)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# FlowOS Backlog Drift Report");
        sb.AppendLine();
        sb.AppendLine($"**Generated:** {report.GeneratedAt}");
        sb.AppendLine($"**Repository:** {report.Owner}/{report.Repository}");
        sb.AppendLine();
        sb.AppendLine("## Summary");
        sb.AppendLine();
        sb.AppendLine($"| Severity | Count |");
        sb.AppendLine($"|----------|-------|");
        sb.AppendLine($"| Error | {report.ErrorCount} |");
        sb.AppendLine($"| Warning | {report.WarningCount} |");
        sb.AppendLine($"| Info | {report.InfoCount} |");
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

        sb.AppendLine("## Findings");
        sb.AppendLine();

        foreach (var group in report.Findings.GroupBy(f => f.Severity).OrderByDescending(g => g.Key))
        {
            sb.AppendLine($"### {group.Key}");
            sb.AppendLine();
            foreach (var finding in group.OrderBy(f => f.IssueNumber))
            {
                var issueRef = finding.IssueNumber.HasValue ? $" (#{finding.IssueNumber})" : string.Empty;
                sb.AppendLine($"- **{finding.Category}**{issueRef}: {finding.Message}");
                if (finding.Evidence is not null)
                {
                    if (finding.Evidence.ExpectedValue is not null)
                    {
                        sb.AppendLine($"  - Expected: `{finding.Evidence.ExpectedValue}`");
                    }

                    if (finding.Evidence.ActualValue is not null)
                    {
                        sb.AppendLine($"  - Actual: `{finding.Evidence.ActualValue}`");
                    }
                }

                sb.AppendLine($"  - Recommended action: {finding.RecommendedAction}");
            }

            sb.AppendLine();
        }

        sb.AppendLine("## Command Evidence");
        sb.AppendLine();
        sb.AppendLine("```");
        sb.AppendLine($"flowos-github drift detect --owner {report.Owner} --repo {report.Repository}");
        sb.AppendLine($"Generated: {report.GeneratedAt}");
        sb.AppendLine($"Findings: {report.Findings.Count} ({report.ErrorCount} errors, {report.WarningCount} warnings)");
        sb.AppendLine("```");

        return sb.ToString();
    }
}
