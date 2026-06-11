using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Process;
using FlowOS.Tools.GitHub.StateExport.Models;
using FlowOS.Tools.GitHub.Traceability;
using FlowOS.Tools.GitHub.Traceability.Models;

namespace FlowOS.Tools.GitHub.Operations;

public sealed record AuditTraceabilityCommand(
    FlowOSGitHubStateSnapshot Snapshot,
    string SnapshotPath);

public sealed class AuditTraceabilityOperation
{
    public Result<TraceAuditReport> Execute(AuditTraceabilityCommand command)
    {
        var snapshot = command.Snapshot;
        var blocking = new List<TraceAuditFinding>();
        var warnings = new List<TraceAuditFinding>();
        var manual = new List<TraceAuditFinding>();

        var linkedIssueNumbers = snapshot.PullRequests
            .SelectMany(pr => pr.LinkedIssueNumbers)
            .ToHashSet();

        var relationsByChild = snapshot.Relations
            .GroupBy(r => r.ChildIssueNumber)
            .ToDictionary(g => g.Key, g => g.ToList());

        int withTraceId = 0, withTrcTbd = 0, missingTraceId = 0;
        int missingParent = 0, missingInvariants = 0, missingEvents = 0, missingCqs = 0;

        foreach (var issue in snapshot.Issues)
        {
            var typeLabel = issue.Labels.FirstOrDefault(l => l.StartsWith("type:", StringComparison.OrdinalIgnoreCase));
            var issueType = ParseIssueType(issue.Title, typeLabel);

            if (issueType is FlowOSIssueType.Unknown)
                continue;

            var fields = TraceBodyParser.Parse(issue.Body);

            // ── Trace IDs ────────────────────────────────────────────────────
            // Epics declare traceability via Trace Scope (per epic.yml); all other types use Trace IDs.
            var traceIdentifier = issueType is FlowOSIssueType.Epic ? fields.TraceScope : fields.TraceIds;

            if (string.IsNullOrWhiteSpace(traceIdentifier))
            {
                missingTraceId++;
                var fieldName = issueType is FlowOSIssueType.Epic ? "Trace Scope" : "Trace IDs";
                var action = issueType is FlowOSIssueType.Epic
                    ? "Add a 'Trace Scope: TRC-<DOMAIN>-<NNN>' line to the epic body per the epic template."
                    : "Add a 'Trace IDs: TRC-<DOMAIN>-<NNN>' line to the issue body. Assign a real trace ID from the traceability matrix (docs/domain/traceability-matrix.md).";
                blocking.Add(new TraceAuditFinding(
                    issue.Number, issue.Title,
                    "TRACE-001",
                    $"#{issue.Number} ({issueType}) has no {fieldName} field.",
                    action));
            }
            else if (TraceBodyParser.IsTrcTbd(traceIdentifier))
            {
                withTrcTbd++;
                blocking.Add(new TraceAuditFinding(
                    issue.Number, issue.Title,
                    "TRACE-002",
                    $"#{issue.Number} ({issueType}) has an unresolved TRC-TBD trace ID.",
                    "Replace TRC-TBD with a real trace ID. Update docs/domain/traceability-matrix.md first, then back-fill the issue."));
            }
            else
            {
                withTraceId++;
            }

            // ── Parent relation (Feature / Task / Bug) ───────────────────────
            if (issueType is FlowOSIssueType.Feature or FlowOSIssueType.Task or FlowOSIssueType.Bug)
            {
                var hasNativeRelation = relationsByChild.ContainsKey(issue.Number);
                var hasBodyMirror = fields.HasParentRelation;

                if (!hasNativeRelation && !hasBodyMirror)
                {
                    missingParent++;
                    blocking.Add(new TraceAuditFinding(
                        issue.Number, issue.Title,
                        "TRACE-003",
                        $"#{issue.Number} ({issueType}) has no parent relation.",
                        "Add the issue as a sub-issue of its parent in GitHub Relations, and mirror with 'Parent relation: #<N>' in the body. See AGENTS.md §Issue requirements."));
                }
                else if (!hasNativeRelation && hasBodyMirror)
                {
                    manual.Add(new TraceAuditFinding(
                        issue.Number, issue.Title,
                        "TRACE-003-MIRROR",
                        $"#{issue.Number} ({issueType}) has only a body-mirror parent relation (no native GitHub relation).",
                        "Promote the body-mirror to a native GitHub sub-issue relation via 'flowos-github relation ensure'."));
                }
            }

            // ── Feature-specific fields ──────────────────────────────────────
            if (issueType is FlowOSIssueType.Feature)
            {
                if (TraceBodyParser.IsMissing(fields.InvariantsCovered))
                {
                    missingInvariants++;
                    warnings.Add(new TraceAuditFinding(
                        issue.Number, issue.Title,
                        "TRACE-004",
                        $"#{issue.Number} (Feature) has no 'Invariants Covered' field.",
                        "Add 'Invariants Covered: INV-<DOMAIN>-<NNN>' from docs/domain/invariants.md. Use 'N/A' only when the feature touches no invariants."));
                }

                if (TraceBodyParser.IsMissing(fields.EventsAffected))
                {
                    missingEvents++;
                    warnings.Add(new TraceAuditFinding(
                        issue.Number, issue.Title,
                        "TRACE-005",
                        $"#{issue.Number} (Feature) has no 'Events Affected' field.",
                        "Add 'Events Affected: <EventName>, ...' from docs/domain/events.md. Use 'N/A' if no domain events are affected."));
                }
            }

            // ── Task-specific fields ─────────────────────────────────────────
            if (issueType is FlowOSIssueType.Task)
            {
                if (TraceBodyParser.IsMissing(fields.CommandQueryScope))
                {
                    missingCqs++;
                    warnings.Add(new TraceAuditFinding(
                        issue.Number, issue.Title,
                        "TRACE-006",
                        $"#{issue.Number} (Task) has no 'Command/Query Scope' field.",
                        "Add 'Command/Query Scope: <CommandName>, ...' from docs/domain/commands-and-queries.md. Use 'N/A' for infrastructure-only tasks."));
                }
            }

            // ── PR link (closed issues) ──────────────────────────────────────
            if (issue.State.Equals("CLOSED", StringComparison.OrdinalIgnoreCase)
                && issueType is FlowOSIssueType.Feature or FlowOSIssueType.Task or FlowOSIssueType.Bug
                && !linkedIssueNumbers.Contains(issue.Number))
            {
                manual.Add(new TraceAuditFinding(
                    issue.Number, issue.Title,
                    "TRACE-007",
                    $"#{issue.Number} ({issueType}) is closed but has no linked PR in this snapshot.",
                    "Verify that a PR was opened for this issue. The snapshot may be stale — re-export with 'flowos-github state export' to refresh PR links."));
            }
        }

        var coverage = new TraceCoverage
        {
            Total = snapshot.Issues.Count(i =>
            {
                var tl = i.Labels.FirstOrDefault(l => l.StartsWith("type:", StringComparison.OrdinalIgnoreCase));
                return ParseIssueType(i.Title, tl) is not FlowOSIssueType.Unknown;
            }),
            WithTraceId = withTraceId,
            WithTrcTbd = withTrcTbd,
            MissingTraceId = missingTraceId,
            MissingParentRelation = missingParent,
            MissingInvariants = missingInvariants,
            MissingEvents = missingEvents,
            MissingCommandQueryScope = missingCqs,
        };

        var report = new TraceAuditReport
        {
            GeneratedAt = DateTimeOffset.UtcNow.ToString("O"),
            Snapshot = command.SnapshotPath,
            IssuesAudited = coverage.Total,
            Coverage = coverage,
            BlockingErrors = blocking,
            Warnings = warnings,
            ManualVerificationRequired = manual,
        };

        return Result<TraceAuditReport>.Success(report);
    }

    private static FlowOSIssueType ParseIssueType(string title, string? typeLabel)
    {
        if (typeLabel is not null)
        {
            return typeLabel.Contains("Epic", StringComparison.OrdinalIgnoreCase) ? FlowOSIssueType.Epic :
                typeLabel.Contains("Feature", StringComparison.OrdinalIgnoreCase) ? FlowOSIssueType.Feature :
                typeLabel.Contains("Task", StringComparison.OrdinalIgnoreCase) ? FlowOSIssueType.Task :
                typeLabel.Contains("Bug", StringComparison.OrdinalIgnoreCase) ? FlowOSIssueType.Bug
                : FlowOSIssueType.Unknown;
        }

        return title.StartsWith("[Epic]", StringComparison.OrdinalIgnoreCase) ? FlowOSIssueType.Epic :
            title.StartsWith("[Feature]", StringComparison.OrdinalIgnoreCase) ? FlowOSIssueType.Feature :
            title.StartsWith("[Task]", StringComparison.OrdinalIgnoreCase) ? FlowOSIssueType.Task :
            title.StartsWith("[Bug]", StringComparison.OrdinalIgnoreCase) ? FlowOSIssueType.Bug
            : FlowOSIssueType.Unknown;
    }
}
