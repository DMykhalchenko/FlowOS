// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.AirAlarm;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Integrations.Infrastructure.AirAlarm;

public sealed class EfAlarmStateReader(IntegrationsDbContext db) : IAlarmStateReader
{
    public const string ManualProvider = ManualAlarm.Provider;

    public async Task<ActiveAlarmState> ReadAsync(string provider, CancellationToken cancellationToken)
    {
        var rows = await db.RegionAlarmStates
            .Where(s => (s.Provider == provider || s.Provider == ManualProvider || s.Provider == HostEndedAlarm.Provider) && s.Level != AlarmLevel.None)
            .Select(s => new { s.Provider, s.RegionId, s.Level, s.ObservedAtUtc })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var red = rows.Where(r => r.Provider == provider && r.Level == AlarmLevel.Red).Select(r => r.RegionId).ToHashSet(StringComparer.Ordinal);
        var yellow = rows.Where(r => r.Provider == provider && r.Level is AlarmLevel.Yellow or AlarmLevel.Partial).Select(r => r.RegionId).ToHashSet(StringComparer.Ordinal);
        var manual = rows.Where(r => r.Provider == ManualProvider && r.Level == AlarmLevel.Red && Guid.TryParse(r.RegionId, out _)).Select(r => Guid.Parse(r.RegionId)).ToHashSet();
        var redSince = rows.Where(r => r.Provider == provider && r.Level == AlarmLevel.Red).ToDictionary(r => r.RegionId, r => r.ObservedAtUtc, StringComparer.Ordinal);
        var manualSince = rows.Where(r => r.Provider == ManualProvider && r.Level == AlarmLevel.Red && Guid.TryParse(r.RegionId, out _)).ToDictionary(r => Guid.Parse(r.RegionId), r => r.ObservedAtUtc);
        var hostEnded = rows.Where(r => r.Provider == HostEndedAlarm.Provider && r.Level == AlarmLevel.Red && Guid.TryParse(r.RegionId, out _)).ToDictionary(r => Guid.Parse(r.RegionId), r => r.ObservedAtUtc);
        return new ActiveAlarmState(red, yellow, manual, redSince, manualSince, hostEnded);
    }

    public async Task<ManualAlarmView?> ReadManualAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        var key = tenantId.Value.ToString();
        var row = await db.RegionAlarmStates
            .Where(s => s.Provider == ManualProvider && s.RegionId == key && s.Level == AlarmLevel.Red)
            .Select(s => new { s.ObservedAtUtc, s.ActorName })
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        return row is null ? null : new ManualAlarmView(row.ObservedAtUtc, row.ActorName);
    }
}
