using System.Text.Json;
using System.Text.Json.Serialization;

namespace FlowOS.Tools.GitHub.Daemon;

internal sealed class DaemonStateStore(string filePath)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static DaemonStateStore Default()
        => new(".tmp/flowos/daemon-state.json");

    public async Task<DaemonState> LoadAsync(CancellationToken ct)
    {
        if (!File.Exists(filePath))
            return DaemonState.Default();

        try
        {
            var json = await File.ReadAllTextAsync(filePath, ct).ConfigureAwait(false);
            var dto = JsonSerializer.Deserialize<DaemonStateDto>(json, JsonOptions);
            if (dto is null)
                return DaemonState.Default();

            return new DaemonState(
                EventCursor: dto.EventCursor ?? DateTimeOffset.UtcNow.AddMinutes(-5),
                LastBacklogSync: dto.LastBacklogSync,
                LastStateExport: dto.LastStateExport,
                LastHealthReport: dto.LastHealthReport)
            {
                CheckedPrShas = dto.CheckedPrShas ?? new Dictionary<int, string>(),
                LastHealthSummary = dto.LastHealthSummary,
            };
        }
        catch (Exception)
        {
            return DaemonState.Default();
        }
    }

    public async Task SaveAsync(DaemonState state, CancellationToken ct)
    {
        var dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrWhiteSpace(dir))
            Directory.CreateDirectory(dir);

        var dto = new DaemonStateDto(
            state.EventCursor,
            state.LastBacklogSync,
            state.LastStateExport,
            state.LastHealthReport,
            state.CheckedPrShas,
            state.LastHealthSummary);

        var json = JsonSerializer.Serialize(dto, JsonOptions);

        // Atomic write: write to temp file then replace.
        var tmp = filePath + ".tmp";
        await File.WriteAllTextAsync(tmp, json, ct).ConfigureAwait(false);
        File.Move(tmp, filePath, overwrite: true);
    }

    private sealed record DaemonStateDto(
        DateTimeOffset? EventCursor,
        DateTimeOffset? LastBacklogSync,
        DateTimeOffset? LastStateExport,
        DateTimeOffset? LastHealthReport,
        IReadOnlyDictionary<int, string>? CheckedPrShas = null,
        DateTimeOffset? LastHealthSummary = null);
}
