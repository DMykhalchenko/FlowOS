// SPDX-License-Identifier: Apache-2.0
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

namespace FlowOS.Web.Offline;

public sealed class OfflineSnapshotStore(IJSRuntime js, ILogger<OfflineSnapshotStore> logger) : IOfflineSnapshotStore
{
    public async ValueTask<bool> IsEnabledAsync(Guid actorId) =>
        await TryAsync(() => js.InvokeAsync<bool>("flowosOfflineSnapshot.isEnabled", actorId.ToString("D")));

    public async ValueTask<bool> OfferShownAsync(Guid actorId) =>
        await TryAsync(() => js.InvokeAsync<bool>("flowosOfflineSnapshot.offer", actorId.ToString("D")));

    public async ValueTask SetEnabledAsync(Guid actorId, bool on) =>
        await TryAsync(() => js.InvokeAsync<bool>("flowosOfflineSnapshot.setEnabled", actorId.ToString("D"), on));

    public async ValueTask<bool> WriteAsync(Guid actorId, string scope, IReadOnlyList<OfflineSnapshotEntry> entries, DateTimeOffset sessionEndsAtUtc) =>
        await TryAsync(() => js.InvokeAsync<bool>("flowosOfflineSnapshot.write", actorId.ToString("D"), scope, entries, sessionEndsAtUtc.UtcDateTime.ToString("O")));

    public async ValueTask SyncAsync(Guid actorId, string scope) =>
        await TryAsync(() => js.InvokeAsync<bool>("flowosOfflineSnapshot.sync", actorId.ToString("D"), scope));

    public async ValueTask ClearAllAsync() =>
        await TryAsync(() => js.InvokeAsync<bool>("flowosOfflineSnapshot.clearAll"));

    public async ValueTask ClearSnapshotAsync() =>
        await TryAsync(() => js.InvokeAsync<bool>("flowosOfflineSnapshot.clearSnapshot"));

    public async ValueTask<SavedSchedule?> ReadAsync(string language)
    {
        SavedSchedule? saved = null;
        await TryAsync(async () =>
        {
            saved = await js.InvokeAsync<SavedSchedule?>("flowosOfflinePage.saved", language);
            return true;
        });
        return saved;
    }

    // The snapshot is a convenience, never a reason to take a circuit down (same stance as DraftStore).
    private async ValueTask<bool> TryAsync(Func<ValueTask<bool>> call)
    {
        try
        {
            return await call();
        }
        catch (Exception ex) when (ex is InvalidOperationException or JSDisconnectedException or OperationCanceledException or ObjectDisposedException)
        {
            return false;
        }
        catch (JSException ex)
        {
            logger.LogWarning(ex, "The offline snapshot store could not be reached; continuing without it.");
            return false;
        }
    }
}
