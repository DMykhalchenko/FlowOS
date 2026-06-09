namespace FlowOS.Tools.GitHub.Deploy;

/// <summary>
/// Backup retention: keep the newest <c>keep</c> dumps per environment, return the rest for deletion.
/// Keys carry a sortable timestamp, so ordinal-descending order puts the newest first. Pure.
/// </summary>
public static class BackupRetention
{
    public static IReadOnlyList<string> SelectForDeletion(IEnumerable<string> keys, int keep)
    {
        var safeKeep = Math.Max(0, keep);
        return keys
            .Where(k => k.EndsWith(".sql", StringComparison.Ordinal))
            .OrderByDescending(k => k, StringComparer.Ordinal)
            .Skip(safeKeep)
            .ToList();
    }
}
