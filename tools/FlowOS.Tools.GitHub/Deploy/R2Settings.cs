namespace FlowOS.Tools.GitHub.Deploy;

/// <summary>
/// Cloudflare R2 (S3-compatible) credentials for Postgres backup upload. Resolved from the host
/// environment (`R2_ACCOUNT_ID`, `R2_ACCESS_KEY_ID`, `R2_SECRET_ACCESS_KEY`, `R2_BACKUP_BUCKET`).
/// Backups stay local-only when these are unset.
/// </summary>
public sealed record R2Settings(string AccountId, string AccessKeyId, string SecretAccessKey, string Bucket)
{
    public string ServiceUrl => $"https://{AccountId}.r2.cloudflarestorage.com";

    /// <summary>Returns settings only when all four values are present; otherwise null. Pure.</summary>
    public static R2Settings? TryCreate(string? accountId, string? accessKeyId, string? secretAccessKey, string? bucket)
    {
        if (string.IsNullOrWhiteSpace(accountId)
            || string.IsNullOrWhiteSpace(accessKeyId)
            || string.IsNullOrWhiteSpace(secretAccessKey)
            || string.IsNullOrWhiteSpace(bucket))
        {
            return null;
        }

        return new R2Settings(accountId.Trim(), accessKeyId.Trim(), secretAccessKey.Trim(), bucket.Trim());
    }

    public static R2Settings? FromEnvironment()
        => TryCreate(
            Environment.GetEnvironmentVariable("R2_ACCOUNT_ID"),
            Environment.GetEnvironmentVariable("R2_ACCESS_KEY_ID"),
            Environment.GetEnvironmentVariable("R2_SECRET_ACCESS_KEY"),
            Environment.GetEnvironmentVariable("R2_BACKUP_BUCKET"));
}
