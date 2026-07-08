using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

public sealed record CreateScheduleSlotCommand(
    TenantId TenantId,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    int Capacity,
    StudioInstructorId? InstructorId = null,
    HallId? HallId = null,
    string? Discipline = null,
    long? PriceKopecks = null,
    string? Description = null);

public sealed class CreateScheduleSlotHandler
{
    private readonly IScheduleSlotRepository _repository;
    private readonly IHallRepository _halls;

    public CreateScheduleSlotHandler(IScheduleSlotRepository repository, IHallRepository halls)
    {
        _repository = repository;
        _halls = halls;
    }

    public async Task<ScheduleSlotDto> HandleAsync(
        CreateScheduleSlotCommand command,
        CancellationToken cancellationToken)
    {
        int? hallCapacity = null;
        if (command.HallId is not null)
        {
            var hall = await _halls.FindAsync(command.HallId.Value, command.TenantId, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("schedule.hall_not_found");
            hallCapacity = hall.Capacity;
        }

        var slot = ScheduleSlot.Create(
            command.TenantId,
            command.Title,
            new TimeRange(command.StartUtc, command.EndUtc),
            command.Capacity,
            command.InstructorId,
            hallId: command.HallId,
            hallCapacity: hallCapacity,
            discipline: command.Discipline,
            priceKopecks: command.PriceKopecks,
            description: command.Description);

        await _repository.AddAsync(slot, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return ScheduleSlotDto.From(slot);
    }
}
