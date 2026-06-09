namespace FlowOS.Tools.GitHub.Deploy;

/// <summary>
/// Object keys for Postgres backups in R2: <c>backups/&lt;env&gt;/&lt;env&gt;-&lt;yyyyMMdd-HHmmss&gt;-&lt;sha&gt;.sql</c>.
/// The embedded UTC timestamp makes keys sort chronologically by ordinal comparison. Pure.
/// </summary>
public static class BackupNaming
{
    public static string Prefix(string environment) => $"backups/{environment}/";

    public static string Key(string environment, DateTimeOffset timestamp, string shortSha)
        => $"{Prefix(environment)}{environment}-{timestamp.ToUniversalTime():yyyyMMdd-HHmmss}-{shortSha}.sql";

    public static string LocalFileName(string environment, DateTimeOffset timestamp, string shortSha)
        => $"{environment}-{timestamp.ToUniversalTime():yyyyMMdd-HHmmss}-{shortSha}.sql";
}
