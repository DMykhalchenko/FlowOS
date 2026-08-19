// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

public sealed record UpdateHallCommand(
    TenantId TenantId, HallId HallId, string Name, int Capacity, string? Equipment, string? PhotoUrl,
    // #2530 — the practices this space welcomes (see CreateHallCommand).
    IReadOnlyList<string>? DisciplinesWelcomed = null);

public sealed class UpdateHallHandler
{
    private readonly IHallRepository _halls;

    public UpdateHallHandler(IHallRepository halls) => _halls = halls;

    public async Task HandleAsync(UpdateHallCommand command, CancellationToken cancellationToken)
    {
        var hall = await _halls.FindAsync(command.HallId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("schedule.hall_not_found");

        hall.Update(command.Name, command.Capacity, command.Equipment, command.PhotoUrl, command.DisciplinesWelcomed);
        await _halls.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
