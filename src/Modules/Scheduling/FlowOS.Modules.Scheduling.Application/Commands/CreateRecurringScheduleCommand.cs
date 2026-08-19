// SPDX-License-Identifier: Apache-2.0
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
    // #2530/#2534 — the space every occurrence happens in. Null resolves to the studio's default space.
    HallId? HallId = null);

public sealed record CreateRecurringScheduleResult(Guid ScheduleId);

public sealed class CreateRecurringScheduleHandler
{
    private readonly IRecurringScheduleRepository _repository;
    private readonly IHallRepository _halls;

    public CreateRecurringScheduleHandler(IRecurringScheduleRepository repository, IHallRepository halls)
    {
        _repository = repository;
        _halls = halls;
    }

    public async Task<CreateRecurringScheduleResult> HandleAsync(
        CreateRecurringScheduleCommand command,
        CancellationToken cancellationToken)
    {
        // #2534 — every occurrence has a place: the named space, or the studio's own.
        var hallId = command.HallId;
        if (hallId is null)
        {
            var spaces = await _halls.GetByTenantAsync(command.TenantId, cancellationToken).ConfigureAwait(false);
            hallId = spaces.Count > 0
                ? spaces[0].Id
                : throw new InvalidOperationException("schedule.studio_has_no_space");
        }

        var schedule = RecurringSchedule.Create(
            command.TenantId,
            command.Title,
            command.Discipline,
            command.Capacity,
            command.InstructorId,
            command.DayOfWeek,
            command.StartTime,
            command.Duration,
            hallId.Value);

        await _repository.AddAsync(schedule, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return new CreateRecurringScheduleResult(schedule.Id.Value);
    }
}
