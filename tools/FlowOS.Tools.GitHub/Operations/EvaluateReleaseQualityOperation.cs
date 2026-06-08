using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Delivery.Models;
using FlowOS.Tools.GitHub.Drift.Models;
using FlowOS.Tools.GitHub.Quality.Models;

namespace FlowOS.Tools.GitHub.Operations;

public sealed record EvaluateReleaseQualityCommand(QualityEvaluationInput Input);

public sealed class EvaluateReleaseQualityOperation
{
    public Result<QualityReport> Execute(EvaluateReleaseQualityCommand command)
    {
        var input = command.Input;
        var gates = new List<QualityGateResult>();
        var findings = new List<QualityFinding>();

        // Gate: Backlog drift
        gates.Add(EvaluateDriftGate(input, findings));

        // Gate: Release readiness
        gates.Add(EvaluateReleaseReadinessGate(input, findings));

        // Gate: PR evidence
        gates.Add(EvaluatePrEvidenceGate(input, findings));

        var verdict = DeriveVerdict(gates);

        return Result<QualityReport>.Success(new QualityReport
        {
            OverallVerdict = verdict,
            Gates = gates,
            Findings = findings,
        });
    }

    private static QualityGateResult EvaluateDriftGate(QualityEvaluationInput input, List<QualityFinding> findings)
    {
        const string gate = "BacklogDrift";

        if (input.DriftReport is null)
        {
            return new QualityGateResult
            {
                Gate = gate,
                State = QualityGateState.ManualVerificationRequired,
                Description = "Drift report not provided — manual verification required.",
                SourceArtifact = input.DriftReportPath,
            };
        }

        var errors = input.DriftReport.Findings.Where(f => f.Severity == FlowOSDriftSeverity.Error).ToArray();
        var warnings = input.DriftReport.Findings.Where(f => f.Severity == FlowOSDriftSeverity.Warning).ToArray();

        foreach (var f in errors)
            findings.Add(new QualityFinding { Gate = gate, State = QualityGateState.Failed, Category = f.Category.ToString(), Detail = f.Message, SourceArtifact = input.DriftReportPath });

        foreach (var f in warnings)
            findings.Add(new QualityFinding { Gate = gate, State = QualityGateState.Warning, Category = f.Category.ToString(), Detail = f.Message, SourceArtifact = input.DriftReportPath });

        var state = errors.Length > 0 ? QualityGateState.Failed
            : warnings.Length > 0 ? QualityGateState.Warning
            : QualityGateState.Passed;

        var desc = state switch
        {
            QualityGateState.Failed  => $"{errors.Length} drift error(s) found.",
            QualityGateState.Warning => $"No drift errors; {warnings.Length} warning(s).",
            _                        => "No drift errors or warnings.",
        };

        return new QualityGateResult { Gate = gate, State = state, Description = desc, SourceArtifact = input.DriftReportPath };
    }

    private static QualityGateResult EvaluateReleaseReadinessGate(QualityEvaluationInput input, List<QualityFinding> findings)
    {
        const string gate = "ReleaseReadiness";

        if (input.ReleaseReadinessReport is null)
        {
            return new QualityGateResult
            {
                Gate = gate,
                State = QualityGateState.ManualVerificationRequired,
                Description = "Release readiness report not provided — manual verification required.",
                SourceArtifact = input.ReleaseReadinessPath,
            };
        }

        var report = input.ReleaseReadinessReport;

        var state = report.Verdict switch
        {
            ReleaseVerdict.NotReady    => QualityGateState.Failed,
            ReleaseVerdict.NeedsReview => QualityGateState.Warning,
            _                          => QualityGateState.Passed,
        };

        foreach (var item in report.BlockingItems)
            findings.Add(new QualityFinding { Gate = gate, State = QualityGateState.Failed, Category = item.Category, Detail = item.Detail, SourceArtifact = input.ReleaseReadinessPath });

        foreach (var item in report.WarningItems)
            findings.Add(new QualityFinding { Gate = gate, State = QualityGateState.Warning, Category = item.Category, Detail = item.Detail, SourceArtifact = input.ReleaseReadinessPath });

        var desc = state switch
        {
            QualityGateState.Failed  => $"Release not ready: {report.BlockingItems.Count} blocking item(s).",
            QualityGateState.Warning => $"Release needs review: {report.WarningItems.Count} warning(s).",
            _                        => "Release readiness passed.",
        };

        return new QualityGateResult { Gate = gate, State = state, Description = desc, SourceArtifact = input.ReleaseReadinessPath };
    }

    private static QualityGateResult EvaluatePrEvidenceGate(QualityEvaluationInput input, List<QualityFinding> findings)
    {
        const string gate = "PrEvidence";

        if (input.PrEvidence is null)
        {
            return new QualityGateResult
            {
                Gate = gate,
                State = QualityGateState.ManualVerificationRequired,
                Description = "PR evidence report not provided — manual verification required.",
                SourceArtifact = input.PrEvidencePath,
            };
        }

        var evidence = input.PrEvidence;

        foreach (var msg in evidence.ManualOnlyMessages)
            findings.Add(new QualityFinding { Gate = gate, State = QualityGateState.ManualVerificationRequired, Category = "ManualOnly", Detail = msg, SourceArtifact = input.PrEvidencePath });

        foreach (var msg in evidence.PendingConfirmMessages)
            findings.Add(new QualityFinding { Gate = gate, State = QualityGateState.Warning, Category = "PendingConfirm", Detail = msg, SourceArtifact = input.PrEvidencePath });

        var state = evidence.ManualOnlyCount > 0 ? QualityGateState.ManualVerificationRequired
            : evidence.PendingConfirmCount > 0 ? QualityGateState.Warning
            : QualityGateState.Passed;

        var desc = state switch
        {
            QualityGateState.ManualVerificationRequired => $"{evidence.ManualOnlyCount} PR finding(s) require human action.",
            QualityGateState.Warning => $"{evidence.PendingConfirmCount} PR finding(s) require confirmation.",
            _ => "PR evidence passed.",
        };

        return new QualityGateResult { Gate = gate, State = state, Description = desc, SourceArtifact = input.PrEvidencePath };
    }

    private static QualityGateState DeriveVerdict(IReadOnlyList<QualityGateResult> gates)
    {
        if (gates.Any(g => g.State == QualityGateState.Failed))
            return QualityGateState.Failed;
        if (gates.Any(g => g.State == QualityGateState.ManualVerificationRequired))
            return QualityGateState.ManualVerificationRequired;
        if (gates.Any(g => g.State == QualityGateState.Warning))
            return QualityGateState.Warning;
        return QualityGateState.Passed;
    }
}
