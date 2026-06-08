using System.Text.Json.Serialization;

namespace FlowOS.Tools.GitHub.Cli.Report;

internal sealed record CommandReport
{
    public required string Command { get; init; }
    public required DateTimeOffset StartedAt { get; init; }
    public long DurationMs { get; set; }
    public int ExitCode { get; set; }
    public int Processed { get; set; }
    public int Warnings { get; set; }
    public int Errors { get; set; }
    public List<ReportFinding> Findings { get; init; } = [];
    public List<string> OutputArtifacts { get; init; } = [];
}

internal sealed record ReportFinding
{
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public required FindingSeverity Severity { get; init; }
    public string? Code { get; init; }
    public string? Target { get; init; }
    public required string Message { get; init; }
}

internal enum FindingSeverity { Info, Warning, Error }
