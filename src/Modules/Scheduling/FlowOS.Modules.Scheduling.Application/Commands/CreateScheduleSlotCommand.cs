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
    StudioInstructorId? InstructorId = null);

public sealed class CreateScheduleSlotHandler
{
    private readonly IScheduleSlotRepository _repository;

    public CreateScheduleSlotHandler(IScheduleSlotRepository repository)
        => _repository = repository;

    public async Task<ScheduleSlotDto> HandleAsync(
        CreateScheduleSlotCommand command,
        CancellationToken cancellationToken)
    {
        var slot = ScheduleSlot.Create(
            command.TenantId,
            command.Title,
            new TimeRange(command.StartUtc, command.EndUtc),
            command.Capacity,
            command.InstructorId);

        await _repository.AddAsync(slot, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return ScheduleSlotDto.From(slot);
    }
}
