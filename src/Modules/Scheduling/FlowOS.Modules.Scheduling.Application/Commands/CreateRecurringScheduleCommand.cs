using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// #2507 — Discipline is required: the series aggregate carried none at all, so every slot it
// materialised was untagged and therefore invisible to every student under the discovery filter (#2500).
public sealed record CreateRecurringScheduleCommand(
    TenantId TenantId,
    string Title,
    string Discipline,
    int Capacity,
    StudioInstructorId? InstructorId,
    DayOfWeek DayOfWeek,
    TimeSpan StartTime,
    TimeSpan Duration,
    // #2530 — the space every occurrence happens in.
    HallId? HallId = null);

public sealed record CreateRecurringScheduleResult(Guid ScheduleId);

public sealed class CreateRecurringScheduleHandler
{
    private readonly IRecurringScheduleRepository _repository;

    public CreateRecurringScheduleHandler(IRecurringScheduleRepository repository)
        => _repository = repository;

    public async Task<CreateRecurringScheduleResult> HandleAsync(
        CreateRecurringScheduleCommand command,
        CancellationToken cancellationToken)
    {
        var schedule = RecurringSchedule.Create(
            command.TenantId,
            command.Title,
            command.Discipline,
            command.Capacity,
            command.InstructorId,
            command.DayOfWeek,
            command.StartTime,
            command.Duration,
            command.HallId);

        await _repository.AddAsync(schedule, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return new CreateRecurringScheduleResult(schedule.Id.Value);
    }
}
