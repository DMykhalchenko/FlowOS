using System.Text;
using System.Text.Json;
using FlowOS.Tools.GitHub.Cli.Report;
using FlowOS.Tools.GitHub.Health.Models;
using FlowOS.Tools.GitHub.Operations;
using FlowOS.Tools.GitHub.StateExport.Models;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tools.GitHub.Cli.Commands;

internal static class HealthReportCommand
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static async Task<int> ExecuteAsync(IServiceProvider provider, string[] args)
    {
        var snapshotPath = CommandHelper.Resolve(args, "--snapshot", null);
        var outMd        = CommandHelper.Resolve(args, "--out", null);
        var outJson      = CommandHelper.Resolve(args, "--json-out", null);

        if (snapshotPath is null)
        {
            Console.Error.WriteLine("Missing required arg. Usage: health report --snapshot <path> [--out <md>] [--json-out <json>]");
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

        var operation = provider.GetRequiredService<GenerateProjectHealthReportOperation>();
        var result = operation.Execute(new GenerateProjectHealthReportCommand(snapshot, snapshotPath));

        if (result.IsFailure)
        {
            Console.Error.WriteLine("Health report generation failed: " + string.Join("; ", result.Errors));
            return 1;
        }

        var report = result.Value!;

        PrintSummary(report);

        if (outMd is not null)
        {
            var dir = Path.GetDirectoryName(outMd);
            if (!string.IsNullOrWhiteSpace(dir))
                Directory.CreateDirectory(dir);
            await File.WriteAllTextAsync(outMd, BuildMarkdown(report)).ConfigureAwait(false);
            Console.WriteLine($"Markdown report written to: {outMd}");
        }

        if (outJson is not null)
        {
            var dir = Path.GetDirectoryName(outJson);
            if (!string.IsNullOrWhiteSpace(dir))
                Directory.CreateDirectory(dir);
            await File.WriteAllTextAsync(outJson, JsonSerializer.Serialize(report, JsonOptions)).ConfigureAwait(false);
            Console.WriteLine($"JSON report written to: {outJson}");
        }

        return report.HasCritical ? 2 : 0;
    }

    private static void PrintSummary(ProjectHealthReport report)
    {
        if (SpectreReportRenderer.Enabled)
        {
            PrintSummarySpectre(report);
            return;
        }

        PrintSummaryPlain(report);
    }

    private static void PrintSummarySpectre(ProjectHealthReport report)
    {
        var s = report.Summary;
        SpectreReportRenderer.Header(
            "Project Health Report",
            ("Snapshot", report.Snapshot),
            ("Verdict", s.Verdict.ToString()));
        SpectreReportRenderer.Summary(
            ("Open issues", s.TotalOpenIssues.ToString()),
            ("Open pull requests", s.TotalOpenPullRequests.ToString()),
            ("Critical", s.CriticalCount.ToString()),
            ("Warnings", s.WarningCount.ToString()));

        RenderFindings("Missing Parent Relations", ReportSeverity.Critical, report.MissingParentRelations);
        RenderFindings("Blocked Issues", ReportSeverity.Critical, report.BlockedIssues);
        RenderFindings("Open Issues in Closed Milestones", ReportSeverity.Critical, report.IssuesInClosedMilestones);
        RenderFindings("Missing Traceability", ReportSeverity.Warning, report.MissingTraceability);
        RenderFindings("Missing Milestones", ReportSeverity.Warning, report.MissingMilestones);
        RenderFindings("Missing Project Assignments", ReportSeverity.Warning, report.MissingProjectAssignments);
        RenderFindings("Stale Issues (needs-info)", ReportSeverity.Warning, report.StaleIssues);
        RenderFindings("Orphaned Pull Requests", ReportSeverity.Warning, report.OrphanedPullRequests);

        var (verdict, sev) = report.HasCritical
            ? ("CRITICAL — blocking health issues found. Exit code 2.", ReportSeverity.Critical)
            : s.Verdict == HealthVerdict.NeedsAttention
                ? ("NEEDS ATTENTION — warnings present. Exit code 0.", ReportSeverity.Warning)
                : ("HEALTHY — no issues found. Exit code 0.", ReportSeverity.Ok);
        SpectreReportRenderer.Verdict(verdict, sev);
    }

    private static void RenderFindings(string heading, ReportSeverity severity, IReadOnlyList<HealthFinding> findings)
        => SpectreReportRenderer.Findings(
            heading, severity,
            findings.Select(f => (f.IssueNumber.HasValue ? $"#{f.IssueNumber}" : "—", f.Detail)).ToList());

    private static void PrintSummaryPlain(ProjectHealthReport report)
    {
        var s = report.Summary;
        Console.WriteLine($"Project Health Report — {report.GeneratedAt}");
        Console.WriteLine($"Snapshot:   {report.Snapshot}");
        Console.WriteLine($"Verdict:    {s.Verdict}");
        Console.WriteLine($"Open issues: {s.TotalOpenIssues}  Open PRs: {s.TotalOpenPullRequests}");
        Console.WriteLine($"Critical: {s.CriticalCount}  Warnings: {s.WarningCount}");
        Console.WriteLine();

        PrintSection("CRITICAL — Missing Parent Relations", report.MissingParentRelations);
        PrintSection("CRITICAL — Blocked Issues", report.BlockedIssues);
        PrintSection("CRITICAL — Open Issues in Closed Milestones", report.IssuesInClosedMilestones);
        PrintSection("WARNING — Missing Traceability", report.MissingTraceability);
        PrintSection("WARNING — Missing Milestones", report.MissingMilestones);
        PrintSection("WARNING — Missing Project Assignments", report.MissingProjectAssignments);
        PrintSection("WARNING — Stale Issues (needs-info)", report.StaleIssues);
        PrintSection("WARNING — Orphaned Pull Requests", report.OrphanedPullRequests);

        Console.WriteLine(report.HasCritical
            ? "Result: CRITICAL — blocking health issues found. Exit code 2."
            : report.Summary.Verdict == HealthVerdict.NeedsAttention
                ? "Result: NEEDS ATTENTION — warnings present. Exit code 0."
                : "Result: HEALTHY — no issues found. Exit code 0.");
    }

    private static void PrintSection(string heading, IReadOnlyList<HealthFinding> findings)
    {
        if (findings.Count == 0) return;
        Console.WriteLine($"{heading} ({findings.Count}):");
        foreach (var f in findings)
            Console.WriteLine($"  #{f.IssueNumber} — {f.Detail}");
        Console.WriteLine();
    }

    private static string BuildMarkdown(ProjectHealthReport report)
    {
        var s = report.Summary;
        var sb = new StringBuilder();

        sb.AppendLine("# FlowOS Project Health Dashboard");
        sb.AppendLine();
        sb.AppendLine($"**Generated:** {report.GeneratedAt}  ");
        sb.AppendLine($"**Snapshot:** `{report.Snapshot}`  ");
        sb.AppendLine($"**Verdict:** `{s.Verdict}`");
        sb.AppendLine();

        sb.AppendLine("## Summary");
        sb.AppendLine();
        sb.AppendLine("| Metric | Count |");
        sb.AppendLine("|--------|-------|");
        sb.AppendLine($"| Open issues | {s.TotalOpenIssues} |");
        sb.AppendLine($"| Open pull requests | {s.TotalOpenPullRequests} |");
        sb.AppendLine($"| Critical findings | {s.CriticalCount} |");
        sb.AppendLine($"| Warning findings | {s.WarningCount} |");
        sb.AppendLine();

        AppendSection(sb, "Missing Parent Relations", "critical", report.MissingParentRelations,
            "Features, Tasks, and Bugs must have a parent relation. Run `flowos-github relation repair` to plan fixes.");
        AppendSection(sb, "Blocked Issues", "critical", report.BlockedIssues,
            "Issues labeled `status:blocked` require unblocking before the iteration can proceed.");
        AppendSection(sb, "Open Issues in Closed Milestones", "critical", report.IssuesInClosedMilestones,
            "Open issues should not remain in closed milestones. Reassign to an active milestone or close the issue.");
        AppendSection(sb, "Missing Traceability", "warning", report.MissingTraceability,
            "Add or resolve Trace IDs. See `docs/domain/traceability-matrix.md`. Run `flowos-github trace audit` for details.");
        AppendSection(sb, "Missing Milestones", "warning", report.MissingMilestones,
            "Assign each open issue to a milestone so delivery capacity can be planned.");
        AppendSection(sb, "Missing Project Assignments", "warning", report.MissingProjectAssignments,
            "Assign issues to the FlowOS Roadmap project so field metadata (Size, Status, Priority) can be tracked.");
        AppendSection(sb, "Stale Issues (needs-info)", "warning", report.StaleIssues,
            "Issues with `status:needs-info` have unresolved process gaps. Run `flowos-github process re-evaluate` to recheck.");
        AppendSection(sb, "Orphaned Pull Requests", "warning", report.OrphanedPullRequests,
            "Open PRs with no linked issues cannot be automatically traced. Add `Closes #N` or `Related: #N` to the PR body.");

        sb.AppendLine("---");
        sb.AppendLine("_Generated by `flowos-github health report`. Re-run after resolving findings._");

        return sb.ToString();
    }

    private static void AppendSection(StringBuilder sb, string heading, string kind,
        IReadOnlyList<HealthFinding> findings, string guidance)
    {
        var emoji = kind == "critical" ? "🔴" : "🟡";
        if (findings.Count == 0)
        {
            sb.AppendLine($"## {emoji} {heading}");
            sb.AppendLine();
            sb.AppendLine("_No findings._");
            sb.AppendLine();
            return;
        }

        sb.AppendLine($"## {emoji} {heading} ({findings.Count})");
        sb.AppendLine();
        sb.AppendLine($"_{guidance}_");
        sb.AppendLine();
        sb.AppendLine("| # | Title | Detail |");
        sb.AppendLine("|---|-------|--------|");
        foreach (var f in findings)
        {
            var num = f.IssueNumber.HasValue ? $"[#{f.IssueNumber}](../../issues/{f.IssueNumber})" : "—";
            var title = EscapeMd(f.Title ?? string.Empty);
            sb.AppendLine($"| {num} | {title} | {EscapeMd(f.Detail)} |");
        }
        sb.AppendLine();
    }

    private static string EscapeMd(string s) => s.Replace("|", "\\|").Replace("[", "\\[").Replace("]", "\\]");
}
