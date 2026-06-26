using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

public sealed record CreateHallCommand(TenantId TenantId, string Name, int Capacity, string? Equipment, string? PhotoUrl);

public sealed class CreateHallHandler
{
    private readonly IHallRepository _halls;

    public CreateHallHandler(IHallRepository halls) => _halls = halls;

    public async Task<HallId> HandleAsync(CreateHallCommand command, CancellationToken cancellationToken)
    {
        var hall = Hall.Create(command.TenantId, command.Name, command.Capacity, command.Equipment, command.PhotoUrl);
        await _halls.AddAsync(hall, cancellationToken).ConfigureAwait(false);
        await _halls.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return hall.Id;
    }
}
