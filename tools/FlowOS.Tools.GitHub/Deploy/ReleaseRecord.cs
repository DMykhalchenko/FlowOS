using System.Text.Json;

namespace FlowOS.Tools.GitHub.Deploy;

/// <summary>An auditable record of one deploy, written to a releases directory for rollback reference.</summary>
public sealed record ReleaseRecord(
    string Environment,
    string SemVer,
    string ShortSha,
    string ImageTag,
    string ComposeFile,
    string? BackupPath,
    string OccurredAtUtc,
    string? ImageDigest = null)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static ReleaseRecord From(
        DeployTarget target, ImageVersion version, string imageTag, string? backupPath, DateTimeOffset occurredAt,
        string? imageDigest = null)
        => new(
            target.Name,
            version.SemVer,
            version.ShortSha,
            imageTag,
            target.ComposeFile,
            backupPath,
            occurredAt.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ"),
            imageDigest);

    /// <summary>Stable, sortable file name: <c>&lt;env&gt;-&lt;timestamp&gt;-&lt;sha&gt;.json</c>.</summary>
    public string FileName()
        => $"{Environment}-{OccurredAtUtc.Replace(':', '-')}-{ShortSha}.json";

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    /// <summary>Human-readable rollback hint: redeploy the previous release record's image tag.</summary>
    public string RollbackHint()
        => $"rollback: redeploy the prior release tag, then restore {BackupPath ?? "the latest pg_dump"} if a data migration must be reverted";
}
