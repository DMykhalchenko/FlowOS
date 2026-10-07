// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Online;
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
    HallId? HallId = null,
    // #6978 / DEC-163 slice 5b — an online template: every occurrence carries the one MeetingLink and no hall.
    // The Pro gate runs first, on the studio that owns the template.
    ClassFormat Format = ClassFormat.InPerson,
    string? MeetingLink = null);

public sealed record CreateRecurringScheduleResult(Guid ScheduleId);

public sealed class CreateRecurringScheduleHandler
{
    private readonly IRecurringScheduleRepository _repository;
    private readonly IHallRepository _halls;
    private readonly IProEntitlementQuery? _pro;

    // `pro` is optional only so existing construction sites keep compiling; DI always supplies it. An
    // online template with no query FAILS CLOSED (platform.pro_required) rather than skipping the gate.
    public CreateRecurringScheduleHandler(
        IRecurringScheduleRepository repository,
        IHallRepository halls,
        IProEntitlementQuery? pro = null)
    {
        _repository = repository;
        _halls = halls;
        _pro = pro;
    }

    public async Task<CreateRecurringScheduleResult> HandleAsync(
        CreateRecurringScheduleCommand command,
        CancellationToken cancellationToken)
    {
        // #6978 — the first guard (the #3179 convention). The subject is the template's OWNER, which this
        // command always makes the studio; there is no practitioner-owned template command.
        if (command.Format == ClassFormat.Online)
        {
            var pro = _pro ?? throw new InvalidOperationException(DomainErrorCodes.Platform.ProRequired);
            if (!await pro.IsProAsync(command.TenantId, cancellationToken).ConfigureAwait(false))
                throw new InvalidOperationException(DomainErrorCodes.Platform.ProRequired);
        }

        // #2534 — every occurrence has a place: the named space, or the studio's own. #6978 — an online
        // template has none: the link is the venue, and naming a hall is refused by the domain rather than
        // resolved here and silently dropped.
        var hallId = command.HallId;
        if (hallId is null && command.Format == ClassFormat.InPerson)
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
            hallId,
            format: command.Format,
            meetingLink: command.MeetingLink);

        await _repository.AddAsync(schedule, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return new CreateRecurringScheduleResult(schedule.Id.Value);
    }
}
