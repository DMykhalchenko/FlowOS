// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Integrations.Domain.Entities;

namespace FlowOS.Modules.Integrations.Application.AirAlarm;

public interface IAlarmSignalStore
{
    /// <summary>Every unit the provider has changed at least once, by region id. Tracked: <see cref="SaveAsync"/> saves their changes.</summary>
    Task<IReadOnlyDictionary<string, RegionAlarmState>> LoadAsync(string provider, CancellationToken cancellationToken);

    /// <summary>Saves the changed states and their inbox entries in ONE transaction, with the events they raised. <see langword="false"/> when an inbox entry already existed — the signal was applied before, by a retry or another instance — and then nothing was saved.</summary>
    Task<bool> SaveAsync(IReadOnlyCollection<RegionAlarmState> changed, IReadOnlyCollection<AlarmSignalInboxEntry> inbox, CancellationToken cancellationToken);
}
