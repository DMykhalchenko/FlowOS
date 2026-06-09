namespace FlowOS.Tools.GitHub.Cli;

/// <summary>
/// Writes output files with an ISO date suffix and prunes old dated files beyond the retention TTL.
/// For each write, two files are produced:
///   - A dated copy:  {dir}/{stem}-{YYYY-MM-DD}{ext}  (permanent until pruned)
///   - A latest copy: {basePath}                       (always the most recent content)
/// Downstream commands continue using the stable latest path unchanged.
/// </summary>
internal static class TimestampedOutputWriter
{
    public static async Task WriteAsync(
        string basePath,
        string content,
        int retentionDays,
        CancellationToken cancellationToken = default)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(basePath)) ?? ".";
        var stem = Path.GetFileNameWithoutExtension(basePath);
        var ext = Path.GetExtension(basePath);
        var dateSuffix = DateTimeOffset.UtcNow.ToString("yyyy-MM-dd");

        Directory.CreateDirectory(dir);

        var datedPath = Path.Combine(dir, $"{stem}-{dateSuffix}{ext}");
        await File.WriteAllTextAsync(datedPath, content, cancellationToken).ConfigureAwait(false);
        await File.WriteAllTextAsync(basePath, content, cancellationToken).ConfigureAwait(false);

        if (retentionDays > 0)
            Prune(dir, stem, ext, retentionDays);
    }

    private static void Prune(string dir, string stem, string ext, int retentionDays)
    {
        var cutoff = DateTimeOffset.UtcNow.AddDays(-retentionDays);
        var pattern = $"{stem}-????-??-??{ext}";

        foreach (var file in Directory.EnumerateFiles(dir, pattern))
        {
            var fileName = Path.GetFileNameWithoutExtension(file);
            var datePart = fileName.Length >= 10 ? fileName[^10..] : null;
            if (datePart is null || !DateTimeOffset.TryParse(datePart, out var fileDate))
                continue;

            if (fileDate < cutoff)
            {
                try { File.Delete(file); }
                catch { /* best-effort; log nothing to avoid noise */ }
            }
        }
    }
}
