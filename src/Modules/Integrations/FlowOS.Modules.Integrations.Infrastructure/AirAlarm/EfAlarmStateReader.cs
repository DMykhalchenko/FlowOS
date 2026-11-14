// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Integrations.Application.AirAlarm;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Integrations.Infrastructure.AirAlarm;

public sealed class EfAlarmStateReader(IntegrationsDbContext db) : IAlarmStateReader
{
    /// <summary>The provider name a hand-announced alarm travels under: «Provider = manual and the space's own region» (blueprint, the manual signal), the region id being the space's tenant id.</summary>
    public const string ManualProvider = "manual";

    public async Task<ActiveAlarmState> ReadAsync(string provider, CancellationToken cancellationToken)
    {
        var rows = await db.RegionAlarmStates
            .Where(s => (s.Provider == provider || s.Provider == ManualProvider) && s.Level != AlarmLevel.None)
            .Select(s => new { s.Provider, s.RegionId, s.Level })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var red = rows.Where(r => r.Provider == provider && r.Level == AlarmLevel.Red).Select(r => r.RegionId).ToHashSet(StringComparer.Ordinal);
        var yellow = rows.Where(r => r.Provider == provider && r.Level is AlarmLevel.Yellow or AlarmLevel.Partial).Select(r => r.RegionId).ToHashSet(StringComparer.Ordinal);
        var manual = rows.Where(r => r.Provider == ManualProvider && r.Level == AlarmLevel.Red && Guid.TryParse(r.RegionId, out _)).Select(r => Guid.Parse(r.RegionId)).ToHashSet();
        return new ActiveAlarmState(red, yellow, manual);
    }
}
