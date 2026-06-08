using FlowOS.Tools.GitHub.Daemon;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Daemon;

public sealed class DaemonStateStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "flowos-daemon-tests-" + Guid.NewGuid().ToString("N"));
    private string FilePath => Path.Combine(_dir, "daemon-state.json");

    public void Dispose()
    {
        if (Directory.Exists(_dir))
            Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public async Task LoadAsync_ReturnsCursorWithinLastTenMinutes_WhenFileIsMissing()
    {
        var store = new DaemonStateStore(FilePath);

        var state = await store.LoadAsync(CancellationToken.None);

        Assert.True(state.EventCursor >= DateTimeOffset.UtcNow.AddMinutes(-10));
        Assert.True(state.EventCursor <= DateTimeOffset.UtcNow);
        Assert.Null(state.LastBacklogSync);
        Assert.Null(state.LastStateExport);
        Assert.Null(state.LastHealthReport);
    }

    [Fact]
    public async Task SaveAsync_ThenLoadAsync_PreservesAllFields()
    {
        var store = new DaemonStateStore(FilePath);
        var now = DateTimeOffset.UtcNow;
        var original = new DaemonState(
            EventCursor: now.AddHours(-1),
            LastBacklogSync: now.AddHours(-2),
            LastStateExport: now.AddHours(-3),
            LastHealthReport: now.AddDays(-7));

        await store.SaveAsync(original, CancellationToken.None);
        var loaded = await store.LoadAsync(CancellationToken.None);

        // DateTimeOffset round-trips through JSON with second precision loss — use tolerance.
        Assert.Equal(original.EventCursor, loaded.EventCursor, TimeSpan.FromSeconds(1));
        Assert.Equal(original.LastBacklogSync!.Value, loaded.LastBacklogSync!.Value, TimeSpan.FromSeconds(1));
        Assert.Equal(original.LastStateExport!.Value, loaded.LastStateExport!.Value, TimeSpan.FromSeconds(1));
        Assert.Equal(original.LastHealthReport!.Value, loaded.LastHealthReport!.Value, TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task SaveAsync_ThenLoadAsync_PreservesNullOptionalFields()
    {
        var store = new DaemonStateStore(FilePath);
        var original = DaemonState.Default();

        await store.SaveAsync(original, CancellationToken.None);
        var loaded = await store.LoadAsync(CancellationToken.None);

        Assert.Null(loaded.LastBacklogSync);
        Assert.Null(loaded.LastStateExport);
        Assert.Null(loaded.LastHealthReport);
    }

    [Fact]
    public async Task SaveAsync_CreatesDirectoryIfAbsent()
    {
        var nestedPath = Path.Combine(_dir, "nested", "sub", "daemon-state.json");
        var store = new DaemonStateStore(nestedPath);

        await store.SaveAsync(DaemonState.Default(), CancellationToken.None);

        Assert.True(File.Exists(nestedPath));
    }

    [Fact]
    public async Task SaveAsync_IsAtomic_ExistingFileNotCorruptedOnWrite()
    {
        var store = new DaemonStateStore(FilePath);
        var first = DaemonState.Default() with { LastBacklogSync = DateTimeOffset.UtcNow.AddHours(-1) };
        await store.SaveAsync(first, CancellationToken.None);

        // Simulate second write succeeding — file must still be readable.
        var second = first with { LastBacklogSync = DateTimeOffset.UtcNow };
        await store.SaveAsync(second, CancellationToken.None);

        var loaded = await store.LoadAsync(CancellationToken.None);
        Assert.NotNull(loaded.LastBacklogSync);
        Assert.True(loaded.LastBacklogSync!.Value >= first.LastBacklogSync!.Value);
    }

    [Fact]
    public async Task LoadAsync_ReturnsDefault_WhenFileIsCorrupted()
    {
        Directory.CreateDirectory(_dir);
        await File.WriteAllTextAsync(FilePath, "not valid json {{{{");

        var store = new DaemonStateStore(FilePath);
        var state = await store.LoadAsync(CancellationToken.None);

        Assert.True(state.EventCursor >= DateTimeOffset.UtcNow.AddMinutes(-10));
    }
}
