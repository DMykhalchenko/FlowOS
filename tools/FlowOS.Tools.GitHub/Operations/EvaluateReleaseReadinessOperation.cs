using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Delivery.Models;
using FlowOS.Tools.GitHub.Drift.Models;
using FlowOS.Tools.GitHub.StateExport.Models;
using static FlowOS.Tools.GitHub.Drift.Models.FlowOSDriftSeverity;

namespace FlowOS.Tools.GitHub.Operations;

public sealed record EvaluateReleaseReadinessCommand(
    FlowOSGitHubStateSnapshot Snapshot,
    string Milestone,
    FlowOSDriftReport? DriftReport = null);

public sealed class EvaluateReleaseReadinessOperation
{
    private static readonly System.Text.RegularExpressions.Regex TraceIdPattern =
        new(@"Trace IDs?:\s*(.+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    public Result<ReleaseReadinessReport> Execute(EvaluateReleaseReadinessCommand command)
    {
        if (string.IsNullOrWhiteSpace(command.Milestone))
            return Result<ReleaseReadinessReport>.Failure("Milestone name is required.");

        var snapshot = command.Snapshot;
        var milestone = command.Milestone;

        var projectFieldsByIssue = snapshot.ProjectItems
            .Where(p => p.IssueNumber > 0)
            .ToDictionary(
                p => p.IssueNumber,
                p => p.Fields.ToDictionary(f => f.Name, f => f.Value, StringComparer.OrdinalIgnoreCase));

        // Issues assigned to this milestone (via GitHub milestone label or Target Milestone project field)
        var milestoneIssues = snapshot.Issues
            .Where(i => string.Equals(i.Milestone, milestone, StringComparison.OrdinalIgnoreCase)
                || (projectFieldsByIssue.TryGetValue(i.Number, out var f)
                    && f.TryGetValue("Target Milestone", out var tm)
                    && string.Equals(tm, milestone, StringComparison.OrdinalIgnoreCase)))
            .ToArray();

        var blocking = new List<ReleaseReadinessItem>();
        var warnings = new List<ReleaseReadinessItem>();
        var gates = new List<ReleaseGateResult>();

        // Gate 1: No open issues without Done status
        var openNotDone = milestoneIssues
            .Where(i => string.Equals(i.State, "OPEN", StringComparison.OrdinalIgnoreCase))
            .Where(i =>
            {
                if (!projectFieldsByIssue.TryGetValue(i.Number, out var fields)) return true;
                fields.TryGetValue("Status", out var status);
                return !string.Equals(status, "Done", StringComparison.OrdinalIgnoreCase);
            })
            .ToArray();

        foreach (var issue in openNotDone)
            blocking.Add(new ReleaseReadinessItem(issue.Number, "OpenIssue", $"Issue #{issue.Number} is open and not Done: {issue.Title}"));

        gates.Add(new ReleaseGateResult("NoOpenIssues", openNotDone.Length == 0,
            openNotDone.Length == 0 ? "All milestone issues are closed or Done." : $"{openNotDone.Length} open issue(s) remain."));

        // Gate 2: No TRC-TBD trace IDs on milestone issues
        var trcTbdIssues = milestoneIssues
            .Where(i => HasTrcTbdTraceId(i.Body))
            .ToArray();

        foreach (var issue in trcTbdIssues)
            blocking.Add(new ReleaseReadinessItem(issue.Number, "TrcTbd", $"Issue #{issue.Number} has unresolved TRC-TBD trace ID."));

        gates.Add(new ReleaseGateResult("NoTrcTbdTraceIds", trcTbdIssues.Length == 0,
            trcTbdIssues.Length == 0 ? "No TRC-TBD trace IDs found." : $"{trcTbdIssues.Length} issue(s) have TRC-TBD trace IDs."));

        // Warning: issues with no trace ID
        var noTraceIssues = milestoneIssues
            .Where(i => !HasAnyTraceId(i.Body))
            .ToArray();

        foreach (var issue in noTraceIssues)
            warnings.Add(new ReleaseReadinessItem(issue.Number, "NoTraceId", $"Issue #{issue.Number} has no trace ID."));

        gates.Add(new ReleaseGateResult("TraceIdCoverage", noTraceIssues.Length == 0,
            noTraceIssues.Length == 0 ? "All milestone issues have trace IDs." : $"{noTraceIssues.Length} issue(s) missing trace IDs (warning only)."));

        // Warning: backlog drift errors from drift report
        if (command.DriftReport is not null)
        {
            var driftErrors = command.DriftReport.Findings
                .Where(f => f.Severity == Error)
                .ToArray();

            foreach (var finding in driftErrors)
                warnings.Add(new ReleaseReadinessItem(finding.IssueNumber, "DriftError", finding.Message));

            gates.Add(new ReleaseGateResult("NoDriftErrors", driftErrors.Length == 0,
                driftErrors.Length == 0 ? "No backlog drift errors." : $"{driftErrors.Length} drift error(s) found (warning only)."));
        }

        // Warning: open PRs linked to milestone issues
        var milestoneIssueNumbers = milestoneIssues.Select(i => i.Number).ToHashSet();
        var openLinkedPrs = snapshot.PullRequests
            .Where(pr => string.Equals(pr.State, "OPEN", StringComparison.OrdinalIgnoreCase))
            .Where(pr => pr.LinkedIssueNumbers.Any(n => milestoneIssueNumbers.Contains(n)))
            .ToArray();

        foreach (var pr in openLinkedPrs)
            warnings.Add(new ReleaseReadinessItem(null, "OpenPR", $"PR #{pr.Number} is open and linked to a milestone issue: {pr.Title}"));

        gates.Add(new ReleaseGateResult("NoOpenLinkedPRs", openLinkedPrs.Length == 0,
            openLinkedPrs.Length == 0 ? "No open PRs linked to milestone issues." : $"{openLinkedPrs.Length} open PR(s) linked to milestone issues (warning only)."));

        // Overall verdict
        var verdict = blocking.Count > 0
            ? ReleaseVerdict.NotReady
            : warnings.Count > 0
                ? ReleaseVerdict.NeedsReview
                : ReleaseVerdict.Ready;

        return Result<ReleaseReadinessReport>.Success(new ReleaseReadinessReport
        {
            Milestone = milestone,
            Verdict = verdict,
            Gates = gates,
            BlockingItems = blocking,
            WarningItems = warnings,
        });
    }

    private static bool HasTrcTbdTraceId(string body)
    {
        if (string.IsNullOrWhiteSpace(body)) return false;
        var match = TraceIdPattern.Match(body);
        if (!match.Success) return false;
        var ids = match.Groups[1].Value;
        return ids.Contains("TRC-TBD", StringComparison.OrdinalIgnoreCase);
    }

    private static bool HasAnyTraceId(string body)
    {
        if (string.IsNullOrWhiteSpace(body)) return false;
        return TraceIdPattern.IsMatch(body);
    }
}
