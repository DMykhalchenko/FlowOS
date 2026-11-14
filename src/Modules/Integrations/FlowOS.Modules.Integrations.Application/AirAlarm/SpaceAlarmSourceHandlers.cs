// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Domain.Entities;
using FlowOS.Modules.Integrations.Domain.Enums;

namespace FlowOS.Modules.Integrations.Application.AirAlarm;

public sealed record GetSpaceAlarmSourceQuery(TenantId TenantId);

public sealed record SetSpaceAlarmSourceCommand(TenantId TenantId, SpaceAlarmSourceMode Mode, string Actor);

/// <summary>What a space chose; a space that never chose is on the map.</summary>
public sealed class GetSpaceAlarmSourceHandler(ISpaceAlarmSourceRepository repository)
{
    public async Task<SpaceAlarmSourceMode> HandleAsync(GetSpaceAlarmSourceQuery query, CancellationToken cancellationToken) =>
        (await repository.FindAsync(query.TenantId, cancellationToken).ConfigureAwait(false))?.Mode ?? SpaceAlarmSourceMode.Map;
}

public sealed class SetSpaceAlarmSourceHandler(ISpaceAlarmSourceRepository repository, TimeProvider clock)
{
    public async Task HandleAsync(SetSpaceAlarmSourceCommand command, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var existing = await repository.FindAsync(command.TenantId, cancellationToken).ConfigureAwait(false);

        if (existing is null)
        {
            // The map is what a space without a row already is: choosing it first writes nothing and raises nothing.
            if (command.Mode == SpaceAlarmSourceMode.Map)
                return;

            await repository.AddAsync(SpaceAlarmSource.Choose(command.TenantId, command.Mode, command.Actor, now), cancellationToken).ConfigureAwait(false);
        }
        else
        {
            existing.ChangeTo(command.Mode, command.Actor, now);
        }

        await repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
