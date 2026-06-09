using System.Text;
using System.Text.Json;
using FlowOS.Tools.GitHub.Operations;
using FlowOS.Tools.GitHub.StateExport.Models;
using FlowOS.Tools.GitHub.Traceability.Models;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tools.GitHub.Cli.Commands;

internal static class TraceAuditCommand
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
            Console.Error.WriteLine("Missing required arg. Usage: trace audit --snapshot <path> [--out <md>] [--json-out <json>]");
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

        var operation = provider.GetRequiredService<AuditTraceabilityOperation>();
        var result = operation.Execute(new AuditTraceabilityCommand(snapshot, snapshotPath));

        if (result.IsFailure)
        {
            Console.Error.WriteLine("Trace audit failed: " + string.Join("; ", result.Errors));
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

        return report.HasBlockingErrors ? 2 : 0;
    }

    private static void PrintSummary(TraceAuditReport report)
    {
        if (FlowOS.Tools.GitHub.Cli.Report.SpectreReportRenderer.Enabled)
        {
            PrintSummarySpectre(report);
            return;
        }

        PrintSummaryPlain(report);
    }

    private static void PrintSummarySpectre(TraceAuditReport report)
    {
        var cov = report.Coverage;
        FlowOS.Tools.GitHub.Cli.Report.SpectreReportRenderer.Header(
            "Trace Audit",
            ("Snapshot", report.Snapshot),
            ("Audited", $"{report.IssuesAudited} issues"),
            ("Coverage", $"{cov.CoveredCount}/{cov.Total} ({cov.CoveragePercent}%)"));

        FlowOS.Tools.GitHub.Cli.Report.SpectreReportRenderer.Findings("Blocking Errors",
            FlowOS.Tools.GitHub.Cli.Report.ReportSeverity.Critical,
            report.BlockingErrors.Select(f => ($"#{f.IssueNumber}", $"[{f.Code}] {f.Message}")).ToList());
        FlowOS.Tools.GitHub.Cli.Report.SpectreReportRenderer.Findings("Warnings",
            FlowOS.Tools.GitHub.Cli.Report.ReportSeverity.Warning,
            report.Warnings.Select(f => ($"#{f.IssueNumber}", $"[{f.Code}] {f.Message}")).ToList());
        FlowOS.Tools.GitHub.Cli.Report.SpectreReportRenderer.Findings("Manual Verification",
            FlowOS.Tools.GitHub.Cli.Report.ReportSeverity.Info,
            report.ManualVerificationRequired.Select(f => ($"#{f.IssueNumber}", $"[{f.Code}] {f.Message}")).ToList());

        FlowOS.Tools.GitHub.Cli.Report.SpectreReportRenderer.Verdict(
            report.HasBlockingErrors ? "FAIL — blocking trace errors found. Exit code 2." : "PASS — no blocking trace errors.",
            report.HasBlockingErrors ? FlowOS.Tools.GitHub.Cli.Report.ReportSeverity.Critical : FlowOS.Tools.GitHub.Cli.Report.ReportSeverity.Ok);
    }

    private static void PrintSummaryPlain(TraceAuditReport report)
    {
        var cov = report.Coverage;
        Console.WriteLine($"Trace Audit — {report.GeneratedAt}");
        Console.WriteLine($"Snapshot:  {report.Snapshot}");
        Console.WriteLine($"Audited:   {report.IssuesAudited} issues");
        Console.WriteLine($"Coverage:  {cov.CoveredCount}/{cov.Total} ({cov.CoveragePercent}%)");
        Console.WriteLine();

        if (report.BlockingErrors.Count > 0)
        {
            Console.WriteLine($"BLOCKING ERRORS ({report.BlockingErrors.Count}):");
            foreach (var f in report.BlockingErrors)
                Console.WriteLine($"  [{f.Code}] #{f.IssueNumber} — {f.Message}");
            Console.WriteLine();
        }

        if (report.Warnings.Count > 0)
        {
            Console.WriteLine($"WARNINGS ({report.Warnings.Count}):");
            foreach (var f in report.Warnings)
                Console.WriteLine($"  [{f.Code}] #{f.IssueNumber} — {f.Message}");
            Console.WriteLine();
        }

        if (report.ManualVerificationRequired.Count > 0)
        {
            Console.WriteLine($"MANUAL VERIFICATION ({report.ManualVerificationRequired.Count}):");
            foreach (var f in report.ManualVerificationRequired)
                Console.WriteLine($"  [{f.Code}] #{f.IssueNumber} — {f.Message}");
            Console.WriteLine();
        }

        Console.WriteLine(report.HasBlockingErrors
            ? "Result: FAIL — blocking trace errors found. Exit code 2."
            : "Result: PASS — no blocking trace errors.");
    }

    private static string BuildMarkdown(TraceAuditReport report)
    {
        var cov = report.Coverage;
        var sb = new StringBuilder();

        sb.AppendLine("# FlowOS Trace Audit Report");
        sb.AppendLine();
        sb.AppendLine($"**Generated:** {report.GeneratedAt}  ");
        sb.AppendLine($"**Snapshot:** `{report.Snapshot}`  ");
        sb.AppendLine($"**Issues audited:** {report.IssuesAudited}  ");
        sb.AppendLine($"**Coverage:** {cov.CoveredCount}/{cov.Total} ({cov.CoveragePercent}%)");
        sb.AppendLine();

        sb.AppendLine("## Coverage Summary");
        sb.AppendLine();
        sb.AppendLine("| Metric | Count |");
        sb.AppendLine("|--------|-------|");
        sb.AppendLine($"| Issues audited | {cov.Total} |");
        sb.AppendLine($"| With valid Trace ID | {cov.WithTraceId} |");
        sb.AppendLine($"| TRC-TBD (unresolved) | {cov.WithTrcTbd} |");
        sb.AppendLine($"| Missing Trace ID | {cov.MissingTraceId} |");
        sb.AppendLine($"| Missing parent relation | {cov.MissingParentRelation} |");
        sb.AppendLine($"| Missing Invariants Covered | {cov.MissingInvariants} |");
        sb.AppendLine($"| Missing Events Affected | {cov.MissingEvents} |");
        sb.AppendLine($"| Missing Command/Query Scope | {cov.MissingCommandQueryScope} |");
        sb.AppendLine();

        AppendSection(sb, "Blocking Errors", report.BlockingErrors, "error");
        AppendSection(sb, "Warnings", report.Warnings, "warning");
        AppendSection(sb, "Manual Verification Required", report.ManualVerificationRequired, "manual");

        sb.AppendLine("---");
        sb.AppendLine($"_Generated by `flowos-github trace audit`. Re-run after resolving findings._");

        return sb.ToString();
    }

    private static void AppendSection(StringBuilder sb, string heading, IReadOnlyList<TraceAuditFinding> findings, string kind)
    {
        if (findings.Count == 0)
        {
            sb.AppendLine($"## {heading}");
            sb.AppendLine();
            sb.AppendLine($"_No {kind} findings._");
            sb.AppendLine();
            return;
        }

        sb.AppendLine($"## {heading} ({findings.Count})");
        sb.AppendLine();

        foreach (var f in findings)
        {
            sb.AppendLine($"### `{f.Code}` — #{f.IssueNumber}: {EscapeMd(f.IssueTitle)}");
            sb.AppendLine();
            sb.AppendLine($"**Finding:** {f.Message}");
            sb.AppendLine();
            sb.AppendLine($"**Recommended action:** {f.RecommendedAction}");
            sb.AppendLine();
        }
    }

    private static string EscapeMd(string s) => s.Replace("[", "\\[").Replace("]", "\\]");
}
