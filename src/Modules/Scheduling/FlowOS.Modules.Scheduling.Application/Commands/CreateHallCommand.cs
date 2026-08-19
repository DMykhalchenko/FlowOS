// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// #2530 (page-canon §6c B) — a space declares the practices it welcomes. Empty = "no opinion", never
// "welcomes nothing": every existing space starts empty, and reading empty as a prohibition would make
// them all unschedulable overnight. It informs; it never blocks (§6c C).
public sealed record CreateHallCommand(
    TenantId TenantId, string Name, int Capacity, string? Equipment, string? PhotoUrl,
    IReadOnlyList<string>? DisciplinesWelcomed = null);

public sealed class CreateHallHandler
{
    private readonly IHallRepository _halls;

    public CreateHallHandler(IHallRepository halls) => _halls = halls;

    public async Task<HallId> HandleAsync(CreateHallCommand command, CancellationToken cancellationToken)
    {
        var hall = Hall.Create(command.TenantId, command.Name, command.Capacity, command.Equipment, command.PhotoUrl,
            command.DisciplinesWelcomed);
        await _halls.AddAsync(hall, cancellationToken).ConfigureAwait(false);
        await _halls.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return hall.Id;
    }
}
