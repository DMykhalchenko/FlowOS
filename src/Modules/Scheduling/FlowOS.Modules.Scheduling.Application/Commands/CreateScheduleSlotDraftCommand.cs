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
    string? MeetingLink = null,
    // DEC-249 item 6 (#7421) — the organiser chosen at wizard step 1. Authoritative for the owner when set;
    // `HostStudio` is refused (a hosting request, DEC-249 D21-K1). Null keeps the pre-#7421 behaviour.
    SlotOrganizer? Organizer = null,
    // DEC-250 (#7423) — terms are chosen at wizard step 4, so a draft may carry them; null = the default.
    PaymentTerms? PaymentTerms = null);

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

        // DEC-249 item 6 (#7421) — a foreign-studio organiser is a hosting request (DEC-249 D21-K1), refused
        // here in #7421; a named organiser otherwise satisfies the owner requirement on its own.
        if (command.Organizer is { Kind: SlotOrganizerKind.HostStudio })
            throw new InvalidOperationException("schedule.hosting_request_required");

        // A default(SlotOrganizer) is non-null (Id = Guid.Empty); refuse it here as the domain does, so it
        // cannot pose as a named organiser and slip past the owner-required guard below.
        if (command.Organizer is { IsUnassigned: true })
            throw new InvalidOperationException("schedule.slot_organiser_required");

        if (command.TenantId is null && command.CreatedByActorId is null && command.Organizer is null)
            throw new InvalidOperationException("schedule.slot_owner_required");

        if (command.HallId is { } hallId && command.TenantId is { } tenantId)
        {
            _ = await _halls.FindAsync(hallId, tenantId, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("schedule.hall_not_found");
        }

        // When an organiser is named the aggregate resolves the owner from it (organisedBy), so the handler
        // passes none — the owner derivation lives in one place (ResolveOwnership). Otherwise a venue-less
        // draft names its practitioner and a studio draft is owned by the studio (defaulted in the aggregate).
        var owner = command.Organizer is not null
            ? (SlotOwner?)null
            : (command.TenantId is null ? SlotOwner.Practitioner(command.CreatedByActorId!.Value) : null);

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
            command.MeetingLink,
            organisedBy: command.Organizer,
            paymentTerms: command.PaymentTerms);

        await _repository.AddAsync(slot, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return slot.Id;
    }
}
