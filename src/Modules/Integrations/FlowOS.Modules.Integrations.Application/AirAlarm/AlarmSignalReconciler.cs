// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using FlowOS.Modules.Integrations.Domain.Entities;
using FlowOS.Modules.Integrations.Domain.Enums;

namespace FlowOS.Modules.Integrations.Application.AirAlarm;

/// <summary>
/// Compares a provider's snapshot with the state FlowOS holds and records only what DIFFERS — so an unchanged poll emits nothing, a restart
/// after missed changes catches up, and a provider that is down changes nothing (the poller does not call this for a failed read). A unit
/// absent from the snapshot is unknown and is left as it was: «the provider did not mention it» is not «it cleared».
/// </summary>
public sealed class AlarmSignalReconciler(IAlarmSignalStore store, TimeProvider clock)
{
    public async Task<int> ReconcileAsync(AlarmSnapshot snapshot, CancellationToken cancellationToken)
    {
        var held = await store.LoadAsync(snapshot.Provider, cancellationToken).ConfigureAwait(false);
        var received = clock.GetUtcNow();
        var changed = new List<RegionAlarmState>();
        var inbox = new List<AlarmSignalInboxEntry>();

        foreach (var (regionId, level) in snapshot.Levels)
        {
            var state = held.TryGetValue(regionId, out var existing)
                ? existing
                : RegionAlarmState.Quiet(snapshot.Provider, regionId, DateTimeOffset.MinValue);

            var sourceEventId = SourceEventId(snapshot.Provider, regionId, level, snapshot.ObservedAtUtc);
            if (!state.Apply(level, sourceEventId, snapshot.ObservedAtUtc, received, snapshot.ActorName))
                continue;

            changed.Add(state);
            inbox.Add(new AlarmSignalInboxEntry(sourceEventId, received));
        }

        if (changed.Count == 0)
            return 0;

        return await store.SaveAsync(changed, inbox, cancellationToken).ConfigureAwait(false) ? changed.Count : 0;
    }

    public static string SourceEventId(string provider, string regionId, AlarmLevel level, DateTimeOffset observedAtUtc)
    {
        var text = string.Create(CultureInfo.InvariantCulture, $"{provider}|{regionId}|{(int)level}|{observedAtUtc.UtcTicks}");
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..32];
    }
}
