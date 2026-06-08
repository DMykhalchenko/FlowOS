namespace FlowOS.Tools.GitHub.Quality.Models;

public sealed record QualityReport
{
    public QualityGateState OverallVerdict { get; init; }
    public IReadOnlyList<QualityGateResult> Gates { get; init; } = Array.Empty<QualityGateResult>();
    public IReadOnlyList<QualityFinding> Findings { get; init; } = Array.Empty<QualityFinding>();
}

public sealed record QualityGateResult
{
    public string Gate { get; init; } = string.Empty;
    public QualityGateState State { get; init; }
    public string Description { get; init; } = string.Empty;
    public string? SourceArtifact { get; init; }
}

public sealed record QualityFinding
{
    public string Gate { get; init; } = string.Empty;
    public QualityGateState State { get; init; }
    public string Category { get; init; } = string.Empty;
    public string Detail { get; init; } = string.Empty;
    public string? SourceArtifact { get; init; }
}
