// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// #7306 / DEC-204 item 7 — the event wizard's «Чернетка». A draft is born with the organiser and a title; everything
// else is optional. `CreatedByActorId` names the owner of a tenant-less (practitioner) draft, exactly as it does for
// CreateScheduleSlotCommand; a studio's draft is owned by the studio.
public sealed record CreateScheduleSlotDraftCommand(
    TenantId? TenantId,
    string Title,
    PlatformActorId? CreatedByActorId = null,
    DateTimeOffset? StartUtc = null,
    DateTimeOffset? EndUtc = null,
    int? Capacity = null,
    string? Discipline = null,
    HallId? HallId = null,
    StudioInstructorId? InstructorId = null,
    long? PriceKopecks = null,
    string? Description = null,
    ClassFormat Format = ClassFormat.InPerson,
    string? MeetingLink = null);

public sealed class CreateScheduleSlotDraftHandler
{
    private readonly IScheduleSlotRepository _repository;
    private readonly IHallRepository _halls;

    public CreateScheduleSlotDraftHandler(IScheduleSlotRepository repository, IHallRepository halls)
    {
        _repository = repository;
        _halls = halls;
    }

    // What is checked here is only what a draft can already be wrong about: a named hall must be the tenant's own, and a
    // half-given time range is refused rather than guessed. The invariants of the aggregate run at OpenBooking, and the
    // checks that live in CreateScheduleSlotHandler rather than the aggregate (the Pro gate on an online class, the
    // discipline taxonomy, the hall / instructor overlap) run when the draft is opened by OpenSlotForBookingHandler
    // (#7860), with the keys of the create path.
    public async Task<ScheduleSlotId> HandleAsync(CreateScheduleSlotDraftCommand command, CancellationToken cancellationToken)
    {
        if (command.StartUtc.HasValue != command.EndUtc.HasValue)
            throw new InvalidOperationException("schedule.slot_invalid_time_range");

        if (command.TenantId is null && command.CreatedByActorId is null)
            throw new InvalidOperationException("schedule.slot_owner_required");

        if (command.HallId is { } hallId && command.TenantId is { } tenantId)
        {
            _ = await _halls.FindAsync(hallId, tenantId, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("schedule.hall_not_found");
        }

        var owner = command.TenantId is null
            ? SlotOwner.Practitioner(command.CreatedByActorId!.Value)
            : (SlotOwner?)null;

        var slot = ScheduleSlot.CreateDraft(
            command.TenantId,
            command.Title,
            owner,
            command.StartUtc is { } start && command.EndUtc is { } end ? new TimeRange(start, end) : null,
            command.Capacity,
            command.Discipline,
            command.HallId,
            command.InstructorId,
            command.PriceKopecks,
            command.Description,
            command.Format,
            command.MeetingLink);

        await _repository.AddAsync(slot, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return slot.Id;
    }
}
