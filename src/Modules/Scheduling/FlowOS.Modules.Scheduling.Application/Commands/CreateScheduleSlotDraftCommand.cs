// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Taxonomy;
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
    // #7476 — see ScheduleSlot.WhatToBring; blank = none.
    string? WhatToBring = null,
    // DEC-249 item 6 (#7421) — the organiser chosen at wizard step 1. Authoritative for the owner when set;
    // `HostStudio` is refused (a hosting request, DEC-249 D21-K1). Null keeps the pre-#7421 behaviour.
    SlotOrganizer? Organizer = null,
    // DEC-250 (#7423) — terms are chosen at wizard step 4, so a draft may carry them; null = the default.
    PaymentTerms? PaymentTerms = null,
    // D52-B1 (#10300) — «Скасувати, якщо мало записів» chosen at wizard step 4; judged when the draft is opened. Null = off. Not carried by a hosting-request draft.
    MinBookingsRule? MinBookings = null,
    // #13155 (D52-X104) — «Нагадати»: the minimum below which the leader is reminded; never together with MinBookings. Null = no reminder.
    int? RemindBelow = null,
    // #7673 (D49-D12) — the leader's confidentiality switch from the wizard's step 4; true only where the class's data is its leader's (a practitioner-owned class), else the aggregate refuses.
    bool Confidential = false,
    // DEC-406 (#10259) — the id the draft is born with, when its Google event was made first under the same id.
    Guid? SlotId = null,
    // #11695 — the rented hall chosen in step «Де» of a practitioner's own draft: remembered, not placed.
    PlannedLeasedHall? RentedHall = null,
    // «Для кого» (#7671): the audiences the class is for. Null is none.
    IReadOnlyList<string>? Audiences = null,
    // #7669 — the class as parts, as CreateScheduleSlotCommand.Parts; null = no parts given. Practice and leader are checked here, as they are when the class is made whole.
    IReadOnlyList<SlotPartInput>? Parts = null,
    // #13378 — the class this draft is a copy of; see ScheduleSlot.CopiedFrom.
    ScheduleSlotId? CopiedFrom = null);

public sealed class CreateScheduleSlotDraftHandler
{
    private readonly IScheduleSlotRepository _repository;
    private readonly IHallRepository _halls;
    private readonly IDisciplineTaxonomyReader? _taxonomy;
    private readonly IStudioInstructorRepository? _roster;

    // Optional so a draft with no parts is built as before; one WITH parts and nothing to check them against fails closed.
    public CreateScheduleSlotDraftHandler(IScheduleSlotRepository repository, IHallRepository halls, IDisciplineTaxonomyReader? taxonomy = null, IStudioInstructorRepository? roster = null)
    {
        _taxonomy = taxonomy;
        _roster = roster;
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

        // D21-O3 — a foreign-studio organiser makes this the teacher's draft of a REQUEST, not a class: it is the teacher's alone (no tenant, no hall,
        // no instructor of that studio) and the studio learns of it only when it is sent (the send-from-draft command).
        if (command.Organizer is { Kind: SlotOrganizerKind.HostStudio } hosting)
            return await CreateRequestDraftAsync(command, hosting, cancellationToken).ConfigureAwait(false);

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

        var parts = await ResolvePartsAsync(command.Parts, command.TenantId, cancellationToken).ConfigureAwait(false);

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
            paymentTerms: command.PaymentTerms,
            slotId: command.SlotId is { } named ? new ScheduleSlotId(named) : null,
            parts: parts);
        if (command.CopiedFrom is { } source)
            slot.NoteCopiedFrom(source);
        slot.SetWhatToBring(command.WhatToBring);
        slot.ApplyLowAttendanceRule(command.MinBookings, command.RemindBelow);
        slot.SetAudiences(command.Audiences ?? []);
        if (command.Confidential)
            slot.SetConfidential(true, leaderOwnsTheData: slot.Owner.Kind == SlotOwnerKind.Practitioner, hasBookings: false);
        if (command.RentedHall is { } rented)
        {
            _ = await _halls.FindAsync(rented.Hall, rented.Studio, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("schedule.hall_not_found");
            slot.PlanLeasedHall(rented);
        }

        await _repository.AddAsync(slot, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return slot.Id;
    }

    private async Task<IReadOnlyList<SlotPart>?> ResolvePartsAsync(IReadOnlyList<SlotPartInput>? given, TenantId? tenantId, CancellationToken cancellationToken)
        => given is null
            ? null
            : await SlotPartsResolver.ResolveAsync(
                given, tenantId, _taxonomy ?? throw new InvalidOperationException("schedule.discipline_unknown"), _roster, cancellationToken).ConfigureAwait(false);

    private async Task<ScheduleSlotId> CreateRequestDraftAsync(CreateScheduleSlotDraftCommand command, SlotOrganizer hosting, CancellationToken cancellationToken)
    {
        // The draft belongs to a person, so the person must be named; a tenant, a hall or a studio instructor would put it where the asked studio (or the
        // teacher's own) could see it, and the foreign studio's hall is assigned by the studio when it confirms.
        if (command.CreatedByActorId is not { } teacher)
            throw new InvalidOperationException("slot_hosting.requester_required");

        if (command.TenantId is not null || command.HallId is not null || command.InstructorId is not null || command.RentedHall is not null)
            throw new InvalidOperationException("schedule.hosting_request_draft_is_personal");

        if (command.StartUtc.HasValue != command.EndUtc.HasValue)
            throw new InvalidOperationException("schedule.slot_invalid_time_range");

        var slot = ScheduleSlot.CreateHostingRequestDraft(
            teacher,
            new TenantId(hosting.Id),
            command.Title,
            command.StartUtc is { } start && command.EndUtc is { } end ? new TimeRange(start, end) : null,
            command.Capacity,
            command.Discipline,
            command.PriceKopecks,
            command.Description,
            command.Format,
            command.MeetingLink,
            command.PaymentTerms);

        await _repository.AddAsync(slot, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return slot.Id;
    }
}
