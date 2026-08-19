// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

public sealed record DeleteHallCommand(TenantId TenantId, HallId HallId);

public sealed class DeleteHallHandler
{
    private readonly IHallRepository _halls;

    public DeleteHallHandler(IHallRepository halls) => _halls = halls;

    public async Task HandleAsync(DeleteHallCommand command, CancellationToken cancellationToken)
    {
        var hall = await _halls.FindAsync(command.HallId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("schedule.hall_not_found");

        await _halls.DeleteAsync(hall, cancellationToken).ConfigureAwait(false);
        await _halls.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
