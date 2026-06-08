using FlowOS.Tools.GitHub.Delivery.Models;
using FlowOS.Tools.GitHub.Drift.Models;
using FlowOS.Tools.GitHub.Operations;
using FlowOS.Tools.GitHub.Quality.Models;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Quality;

public sealed class EvaluateReleaseQualityOperationTests
{
    private readonly EvaluateReleaseQualityOperation _operation = new();

    private static FlowOSDriftReport DriftWith(params (FlowOSDriftSeverity severity, string message)[] findings)
        => new()
        {
            Findings = findings
                .Select(f => new FlowOSDriftFinding { Severity = f.severity, Message = f.message })
                .ToArray(),
        };

    private static ReleaseReadinessReport ReadinessWith(ReleaseVerdict verdict,
        IReadOnlyList<ReleaseReadinessItem>? blocking = null,
        IReadOnlyList<ReleaseReadinessItem>? warnings = null)
        => new()
        {
            Milestone = "M4",
            Verdict = verdict,
            BlockingItems = blocking ?? Array.Empty<ReleaseReadinessItem>(),
            WarningItems = warnings ?? Array.Empty<ReleaseReadinessItem>(),
        };

    private static PrEvidenceInput PrEvidence(int pendingConfirm = 0, int manualOnly = 0)
        => new()
        {
            IsClean = pendingConfirm == 0 && manualOnly == 0,
            PendingConfirmCount = pendingConfirm,
            ManualOnlyCount = manualOnly,
            PendingConfirmMessages = Enumerable.Range(0, pendingConfirm).Select(i => $"pending-{i}").ToArray(),
            ManualOnlyMessages = Enumerable.Range(0, manualOnly).Select(i => $"manual-{i}").ToArray(),
        };

    // --- Verdict precedence ---

    [Fact]
    public void Execute_VerdictFailed_WhenAnyGateFails()
    {
        var input = new QualityEvaluationInput
        {
            DriftReport = DriftWith((FlowOSDriftSeverity.Error, "drift error")),
        };

        var result = _operation.Execute(new EvaluateReleaseQualityCommand(input));

        Assert.True(result.IsSuccess);
        Assert.Equal(QualityGateState.Failed, result.Value!.OverallVerdict);
    }

    [Fact]
    public void Execute_VerdictMVR_WhenNoFailuresAndAnyGateMVR()
    {
        var input = new QualityEvaluationInput
        {
            // All three reports absent → all gates MVR
        };

        var result = _operation.Execute(new EvaluateReleaseQualityCommand(input));

        Assert.True(result.IsSuccess);
        Assert.Equal(QualityGateState.ManualVerificationRequired, result.Value!.OverallVerdict);
    }

    [Fact]
    public void Execute_VerdictWarning_WhenNoFailuresOrMVRAndWarningsExist()
    {
        var input = new QualityEvaluationInput
        {
            DriftReport = DriftWith((FlowOSDriftSeverity.Warning, "drift warn")),
            ReleaseReadinessReport = ReadinessWith(ReleaseVerdict.Ready),
            PrEvidence = PrEvidence(),
        };

        var result = _operation.Execute(new EvaluateReleaseQualityCommand(input));

        Assert.True(result.IsSuccess);
        Assert.Equal(QualityGateState.Warning, result.Value!.OverallVerdict);
    }

    [Fact]
    public void Execute_VerdictPassed_WhenAllGatesPass()
    {
        var input = new QualityEvaluationInput
        {
            DriftReport = DriftWith(),
            ReleaseReadinessReport = ReadinessWith(ReleaseVerdict.Ready),
            PrEvidence = PrEvidence(),
        };

        var result = _operation.Execute(new EvaluateReleaseQualityCommand(input));

        Assert.True(result.IsSuccess);
        Assert.Equal(QualityGateState.Passed, result.Value!.OverallVerdict);
    }

    [Fact]
    public void Execute_FailedTakesPrecedenceOverMVR()
    {
        var input = new QualityEvaluationInput
        {
            DriftReport = DriftWith((FlowOSDriftSeverity.Error, "error")),
            // release readiness absent → MVR
        };

        var result = _operation.Execute(new EvaluateReleaseQualityCommand(input));

        Assert.True(result.IsSuccess);
        Assert.Equal(QualityGateState.Failed, result.Value!.OverallVerdict);
    }

    // --- Drift gate ---

    [Fact]
    public void Execute_DriftGate_MVR_WhenReportAbsent()
    {
        var input = new QualityEvaluationInput { DriftReport = null };

        var result = _operation.Execute(new EvaluateReleaseQualityCommand(input));

        var gate = result.Value!.Gates.Single(g => g.Gate == "BacklogDrift");
        Assert.Equal(QualityGateState.ManualVerificationRequired, gate.State);
    }

    [Fact]
    public void Execute_DriftGate_Failed_WhenErrorFindingsPresent()
    {
        var input = new QualityEvaluationInput
        {
            DriftReport = DriftWith((FlowOSDriftSeverity.Error, "missing label")),
            ReleaseReadinessReport = ReadinessWith(ReleaseVerdict.Ready),
            PrEvidence = PrEvidence(),
        };

        var result = _operation.Execute(new EvaluateReleaseQualityCommand(input));

        var gate = result.Value!.Gates.Single(g => g.Gate == "BacklogDrift");
        Assert.Equal(QualityGateState.Failed, gate.State);
        Assert.Contains(result.Value.Findings, f => f.Gate == "BacklogDrift" && f.State == QualityGateState.Failed);
    }

    // --- Release readiness gate ---

    [Fact]
    public void Execute_ReadinessGate_Failed_WhenVerdictNotReady()
    {
        var blocking = new[] { new ReleaseReadinessItem(1, "OpenIssue", "Issue #1 open") };
        var input = new QualityEvaluationInput
        {
            DriftReport = DriftWith(),
            ReleaseReadinessReport = ReadinessWith(ReleaseVerdict.NotReady, blocking: blocking),
            PrEvidence = PrEvidence(),
        };

        var result = _operation.Execute(new EvaluateReleaseQualityCommand(input));

        var gate = result.Value!.Gates.Single(g => g.Gate == "ReleaseReadiness");
        Assert.Equal(QualityGateState.Failed, gate.State);
    }

    [Fact]
    public void Execute_ReadinessGate_Warning_WhenVerdictNeedsReview()
    {
        var input = new QualityEvaluationInput
        {
            DriftReport = DriftWith(),
            ReleaseReadinessReport = ReadinessWith(ReleaseVerdict.NeedsReview),
            PrEvidence = PrEvidence(),
        };

        var result = _operation.Execute(new EvaluateReleaseQualityCommand(input));

        var gate = result.Value!.Gates.Single(g => g.Gate == "ReleaseReadiness");
        Assert.Equal(QualityGateState.Warning, gate.State);
    }

    // --- PR evidence gate ---

    [Fact]
    public void Execute_PrEvidenceGate_MVR_WhenAbsent()
    {
        var input = new QualityEvaluationInput { PrEvidence = null };

        var result = _operation.Execute(new EvaluateReleaseQualityCommand(input));

        var gate = result.Value!.Gates.Single(g => g.Gate == "PrEvidence");
        Assert.Equal(QualityGateState.ManualVerificationRequired, gate.State);
    }

    [Fact]
    public void Execute_PrEvidenceGate_MVR_WhenManualOnlyFindingsPresent()
    {
        var input = new QualityEvaluationInput
        {
            DriftReport = DriftWith(),
            ReleaseReadinessReport = ReadinessWith(ReleaseVerdict.Ready),
            PrEvidence = PrEvidence(manualOnly: 2),
        };

        var result = _operation.Execute(new EvaluateReleaseQualityCommand(input));

        var gate = result.Value!.Gates.Single(g => g.Gate == "PrEvidence");
        Assert.Equal(QualityGateState.ManualVerificationRequired, gate.State);
    }

    [Fact]
    public void Execute_PrEvidenceGate_Warning_WhenPendingConfirmOnly()
    {
        var input = new QualityEvaluationInput
        {
            DriftReport = DriftWith(),
            ReleaseReadinessReport = ReadinessWith(ReleaseVerdict.Ready),
            PrEvidence = PrEvidence(pendingConfirm: 1),
        };

        var result = _operation.Execute(new EvaluateReleaseQualityCommand(input));

        var gate = result.Value!.Gates.Single(g => g.Gate == "PrEvidence");
        Assert.Equal(QualityGateState.Warning, gate.State);
    }

    // --- Determinism ---

    [Fact]
    public void Execute_ProducesDeterministicOutput()
    {
        var input = new QualityEvaluationInput
        {
            DriftReport = DriftWith((FlowOSDriftSeverity.Warning, "warn")),
            ReleaseReadinessReport = ReadinessWith(ReleaseVerdict.Ready),
            PrEvidence = PrEvidence(),
        };

        var first  = _operation.Execute(new EvaluateReleaseQualityCommand(input));
        var second = _operation.Execute(new EvaluateReleaseQualityCommand(input));

        Assert.Equal(first.Value!.OverallVerdict, second.Value!.OverallVerdict);
        Assert.Equal(first.Value.Findings.Count, second.Value.Findings.Count);
    }
}
