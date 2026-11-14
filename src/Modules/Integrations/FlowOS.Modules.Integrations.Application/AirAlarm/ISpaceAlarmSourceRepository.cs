// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Domain.Entities;

namespace FlowOS.Modules.Integrations.Application.AirAlarm;

public interface ISpaceAlarmSourceRepository
{
    Task<SpaceAlarmSource?> FindAsync(TenantId tenantId, CancellationToken cancellationToken);

    /// <summary>The spaces that chose «Лише вручну»: the map is not theirs, so a red region does not hold their classes.</summary>
    Task<IReadOnlySet<TenantId>> ListManualAsync(CancellationToken cancellationToken);

    Task AddAsync(SpaceAlarmSource source, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
