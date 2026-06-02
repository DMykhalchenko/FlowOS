using System.Text.Json;
using FlowOS.Tools.GitHub.Process;

namespace FlowOS.Tools.GitHub.Audit;

public sealed class AuditLogger
{
    private readonly string _auditPath;
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = false };

    public AuditLogger(string auditPath)
    {
        _auditPath = auditPath;
    }

    public async Task LogAppliedAsync(string command, string subject, IReadOnlyList<ProcessFinding> applied, CancellationToken cancellationToken)
    {
        if (applied.Count == 0) return;

        var dir = Path.GetDirectoryName(_auditPath);
        if (dir is not null) Directory.CreateDirectory(dir);

        var entries = applied.Select(f => new AuditEntry(
            DateTimeOffset.UtcNow,
            command,
            subject,
            f.Code,
            f.Message,
            f.Field));

        await using var stream = new FileStream(_auditPath, FileMode.Append, FileAccess.Write, FileShare.Read);
        await using var writer = new StreamWriter(stream);
        foreach (var entry in entries)
        {
            var line = JsonSerializer.Serialize(entry, Options);
            await writer.WriteLineAsync(line.AsMemory(), cancellationToken).ConfigureAwait(false);
        }
    }

    private sealed record AuditEntry(
        DateTimeOffset Timestamp,
        string Command,
        string Subject,
        string Code,
        string Message,
        string? Field);
}
