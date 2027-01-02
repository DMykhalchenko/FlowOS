// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Offline;

// ADR-0031 — the device-side half of the offline snapshot: IndexedDB through offline-snapshot.js, never Cache Storage. Every call is
// best-effort: before the browser is there (prerender), after it is gone, or with no IndexedDB, nothing is kept and nothing throws.
public interface IOfflineSnapshotStore
{
    // The setting «Зберігати розклад на цьому пристрої» — off until switched on, per device AND per actor.
    ValueTask<bool> IsEnabledAsync(Guid actorId);

    // The one-time offer of an installed PWA: true while the switch was never turned on and for 30 days from the first time it was drawn. Always false in a browser tab.
    ValueTask<bool> OfferShownAsync(Guid actorId);

    // Switching OFF deletes the snapshot on the spot.
    ValueTask SetEnabledAsync(Guid actorId, bool on);

    // Replaces the snapshot of this actor. false = nothing was written (switch off, no usable session end, no storage).
    ValueTask<bool> WriteAsync(Guid actorId, string scope, IReadOnlyList<OfflineSnapshotEntry> entries, DateTimeOffset sessionEndsAtUtc);

    // Another actor than the stored one, or another scope (a switch of the space or the facet), removes what is stored.
    ValueTask SyncAsync(Guid actorId, string scope);

    // The person is signed out of this device: what was written goes, the choice stays (as on the site's sign-out).
    ValueTask ClearSnapshotAsync();

    // What may be drawn with no connection, in words; null with no copy, a copy past its term or nothing ahead in it.
    ValueTask<SavedSchedule?> ReadAsync(string language);

    // Erasure of the account on this device: the snapshot and the choice with it.
    ValueTask ClearAllAsync();
}
