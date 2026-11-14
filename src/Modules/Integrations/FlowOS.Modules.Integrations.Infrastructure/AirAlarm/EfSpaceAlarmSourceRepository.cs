// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.AirAlarm;
using FlowOS.Modules.Integrations.Domain.Entities;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Integrations.Infrastructure.AirAlarm;

public sealed class EfSpaceAlarmSourceRepository(IntegrationsDbContext db) : ISpaceAlarmSourceRepository
{
    public Task<SpaceAlarmSource?> FindAsync(TenantId tenantId, CancellationToken cancellationToken) =>
        db.SpaceAlarmSources.FirstOrDefaultAsync(s => s.TenantId == tenantId, cancellationToken);

    public async Task<IReadOnlySet<TenantId>> ListManualAsync(CancellationToken cancellationToken) =>
        (await db.SpaceAlarmSources.Where(s => s.Mode == SpaceAlarmSourceMode.Manual).Select(s => s.TenantId).ToListAsync(cancellationToken).ConfigureAwait(false)).ToHashSet();

    public async Task AddAsync(SpaceAlarmSource source, CancellationToken cancellationToken) =>
        await db.SpaceAlarmSources.AddAsync(source, cancellationToken).ConfigureAwait(false);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
