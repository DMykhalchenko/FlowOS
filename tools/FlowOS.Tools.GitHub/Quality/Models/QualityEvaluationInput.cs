using FlowOS.Tools.GitHub.Delivery.Models;
using FlowOS.Tools.GitHub.Drift.Models;

namespace FlowOS.Tools.GitHub.Quality.Models;

public sealed record QualityEvaluationInput
{
    public FlowOSDriftReport? DriftReport { get; init; }
    public ReleaseReadinessReport? ReleaseReadinessReport { get; init; }
    public PrEvidenceInput? PrEvidence { get; init; }

    // Source paths carried for report artifact links
    public string? DriftReportPath { get; init; }
    public string? ReleaseReadinessPath { get; init; }
    public string? PrEvidencePath { get; init; }
}

/// <summary>Lightweight projection of PR evidence needed for quality gate evaluation.</summary>
public sealed record PrEvidenceInput
{
    public bool IsClean { get; init; }
    public int PendingConfirmCount { get; init; }
    public int ManualOnlyCount { get; init; }
    public IReadOnlyList<string> ManualOnlyMessages { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> PendingConfirmMessages { get; init; } = Array.Empty<string>();
}
