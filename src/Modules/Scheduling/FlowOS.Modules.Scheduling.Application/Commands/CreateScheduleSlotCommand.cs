// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Geo;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// #2507 — Discipline is required. A class without a practice is nobody's class: since #2500 the
// student's disciplines hard-filter discovery, so an untagged slot reaches no feed at all.
public sealed record CreateScheduleSlotCommand(
    // #4952/DEC-109 — nullable: a venue-less (street/outdoor/pop-up, DEC-107) slot has no tenant at all.
    // When null, CreatedByActorId is REQUIRED (the practitioner is the only legal owner of a slot with
    // no studio to default to).
    TenantId? TenantId,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    int Capacity,
    string Discipline,
    // #2534 — the PLACE. Optional at the boundary, required in the domain: when the caller names none,
    // the handler resolves the studio's default space (every studio has one — the studio IS a space until
    // its owner says otherwise), so the rule never blocks a first-run host who has authored no halls yet.
    HallId? HallId = null,
    StudioInstructorId? InstructorId = null,
    long? PriceKopecks = null,
    string? Description = null,
    // #7476 — see ScheduleSlot.WhatToBring; blank = none.
    string? WhatToBring = null,
    // The class cover image URL (#2095): the Web host uploads the file via MediaUploadService first
    // (same shape as Hall.PhotoUrl) and carries only the resulting URL here.
    string? CoverImageUrl = null,
    // #3330 — Class or Masterclass only; Series always goes through CreateSlotSeriesCommand, which is
    // the only path allowed to pair EventType.Series with a RecurrenceGroupId.
    ScheduleEventType EventType = ScheduleEventType.Class,
    // #3659 (owner ruling, variant 3, 2026-08-07) — a slot created through the normal host flow opens
    // for booking immediately; staying a Draft is now the DELIBERATE exception, not the silent default.
    // Before this, every slot was created Draft and needed a SECOND action ("Відкрити для бронювання")
    // to become visible to clients — a host who filled the whole form and pressed create believed the
    // class was published while the storefront stayed empty (Zenbook's live-run finding). A hint on the
    // form (the earlier version of this fix, PR #3784) was rejected: it would have needed a CONDITIONAL
    // default to stay true, which is the same defect in a new shape ("I filled it in and it's still a
    // draft, for a reason I have to remember"). `true` is a plain, unconditional default; a host who
    // wants a draft passes `false` via the form's explicit "Зберегти чернеткою" action.
    bool OpenForBooking = true,
    // #4626 / DEC-094 rule 2 — WHO is creating this, when that is a platform actor rather than the studio
    // itself. Null keeps every existing caller unchanged and the slot studio-owned; a value is looked up
    // against this tenant's live HostLease grants, and an actor who holds one gets a slot owned by THEM.
    //
    // Passing an actor is not itself a claim of ownership: a studio host has an actor id too. Absent a
    // grant the answer is the default, so this can never take a slot away from the venue by accident.
    PlatformActorId? CreatedByActorId = null,
    // #6479 — a venue-less slot's own display location and (optional) GPS point. A tenant-owned slot
    // keeps resolving its location from the hall's name (see the handler); these carry the practitioner's
    // own typed address instead, since there is no hall to name one for them.
    string? Location = null,
    GeoCoordinates? GeoLocation = null,
    // #6765 — the host named the person an Individual session is for: the slot stays out of every public
    // listing (ScheduleSlot.ByInvitation, INV-SCH-007).
    bool ByInvitation = false,
    // #6978 / DEC-163 — Online needs MeetingLink and no hall; the Pro gate runs first, on the slot's OWNER
    // (the studio when a tenant is named, the practitioner otherwise), never on the caller.
    ClassFormat Format = ClassFormat.InPerson,
    string? MeetingLink = null,
    // DEC-249 item 6 (#7421) — WHO organises the class, chosen in wizard step 1. When set it is authoritative:
    // the owner, the payment recipient and the Pro-limit subject are all the organiser's (not the venue's),
    // so it overrides the CreatedByActorId/HostLease resolution below. `HostStudio` is refused here (a
    // foreign-studio class is a hosting request, DEC-249 D21-K1); only `Self`/`OwnSpace` are accepted in
    // #7421. Null keeps every existing caller unchanged — the organiser is then derived from the owner.
    SlotOrganizer? Organizer = null,
    // DEC-250 (#7423) — the payment terms chosen in the wizard (timing + trial offer). Null = the default
    // (OnSite + None), today's behaviour. A studio class's Timing is unread (the studio policy governs); the
    // trial offer is always the slot's.
    PaymentTerms? PaymentTerms = null,
    // DEC-229 item 3 (#7345) — the class as an ordered list of parts. Null = no parts given (reads as one part, today's behaviour for
    // every caller). Part 0 must carry the command's own Discipline and InstructorId; the minutes must add up to the class's length.
    IReadOnlyList<SlotPartInput>? Parts = null,
    // D52-B1 (#10300) — «Скасувати, якщо мало записів». Null = the rule is off (every class before it).
    MinBookingsRule? MinBookings = null,
    // #13155 (D52-X104) — «Нагадати»: the minimum below which the leader is reminded; never together with MinBookings. Null = no reminder.
    int? RemindBelow = null,
    // #7673 (D49-D12) — the leader's confidentiality switch from the wizard's step 4; true only where the class's data is its leader's (a practitioner-owned class), else the aggregate refuses.
    bool Confidential = false,
    // DEC-406 (#10259) — the id the class is born with, when its Google event was made first under the same id.
    Guid? SlotId = null,
    // «Для кого» (#7671): the audiences the class is for. Null is none.
    IReadOnlyList<string>? Audiences = null);

// One part of a class as the caller states it; the place in the list is its order.
public sealed record SlotPartInput(string Discipline, StudioInstructorId? LeaderId, int Minutes);

public sealed class CreateScheduleSlotHandler
{
    private readonly IScheduleSlotRepository _repository;
    private readonly IHallRepository _halls;
    private readonly IDisciplineTaxonomyReader _taxonomy;
    private readonly IConfidentialClassDefaults? _confidentialDefaults;
    private readonly ILeasedHostGrantRepository _grants;
    private readonly IPlanQuotaQuery? _quota;
    private readonly INewPrepayClassGate? _prepayGate;
    private readonly IScheduleTimeZone? _zone;
    private readonly IHallRentalClosure? _closure;
    private readonly IStudioInstructorRepository? _roster;
    private readonly ITeacherOwnDisciplinesReader? _ownDisciplines;
    private readonly IReleaseFlagGate? _flags;

    // `pro` is optional only so the ~35 existing construction sites keep compiling; DI always supplies it.
    // An online create with no query FAILS CLOSED (platform.pro_required) rather than skipping the gate.
    // `roster` is optional for the same reason; a class with parts and no roster to check them against fails closed too.
    public CreateScheduleSlotHandler(
        IScheduleSlotRepository repository,
        IHallRepository halls,
        IDisciplineTaxonomyReader taxonomy,
        ILeasedHostGrantRepository grants,
        IPlanQuotaQuery? quota = null,
        IScheduleTimeZone? zone = null,
        IHallRentalClosure? closure = null,
        IStudioInstructorRepository? roster = null,
        IConfidentialClassDefaults? confidentialDefaults = null,
        INewPrepayClassGate? prepayGate = null,
        ITeacherOwnDisciplinesReader? ownDisciplines = null,
        IReleaseFlagGate? flags = null)
    {
        _ownDisciplines = ownDisciplines;
        _flags = flags;
        _prepayGate = prepayGate;
        _confidentialDefaults = confidentialDefaults;
        _roster = roster;
        _closure = closure;
        _repository = repository;
        _halls = halls;
        _taxonomy = taxonomy;
        _grants = grants;
        _quota = quota;
        _zone = zone;
    }

    public async Task<ScheduleSlotDto> HandleAsync(
        CreateScheduleSlotCommand command,
        CancellationToken cancellationToken)
    {
        // DEC-249 item 6 (#7421) — when the wizard named an organiser it decides the owner, the payment
        // recipient and the Pro-limit subject (D21-O2), overriding the CreatedByActorId/HostLease resolution
        // below. A foreign-studio organiser is a hosting request (DEC-249 D21-K1), refused here in #7421.
        if (command.Organizer is { Kind: SlotOrganizerKind.HostStudio })
            throw new InvalidOperationException("schedule.hosting_request_required");

        // A default(SlotOrganizer) is non-null (Kind defaults to Self, Id = Guid.Empty), so it would slip past
        // the owner-required guard below and drive the online quota against an empty actor before the domain
        // rejects it. Refuse it here, at the boundary, exactly as the domain does (schedule.slot_organiser_required).
        if (command.Organizer is { IsUnassigned: true })
            throw new InvalidOperationException("schedule.slot_organiser_required");

        var organiserOwner = command.Organizer?.ResolveOwner();

        // The online quota reads the OWNER (DEC-094 rules 3/7): follow the organiser when one is named, so
        // the quota subject and the slot owner can never disagree (no «venue vs organiser» drift).
        var (quotaTenant, quotaActor) = organiserOwner is { } subject
            ? (subject.Kind == SlotOwnerKind.Studio ? new TenantId(subject.Id) : (TenantId?)null,
               subject.Kind == SlotOwnerKind.Practitioner ? new PlatformActorId(subject.Id) : (PlatformActorId?)null)
            : (command.TenantId, command.CreatedByActorId);

        // #6978 / #7341 — the first guard, before any domain validation (the #3179 convention): an online class counts against the owner's
        // weekly quota (DEC-222), which Pro does not have.
        if (command.Format.HasOnlinePart())
            await OnlineClassQuota
                .EnsureWithinAsync(_quota, _repository, _zone?.Zone ?? TimeZoneInfo.Utc, quotaTenant, quotaActor, [command.StartUtc], cancellationToken)
                .ConfigureAwait(false);

        // D52-X66b (2) — a teacher's new class that can only be paid online waits for the next month once the limit is used up; a studio's takes its policy.
        await NewPrepayClassCheck
            .EnsureAllowedAsync(_prepayGate, quotaTenant is null ? quotaActor : null, command.PaymentTerms ?? PaymentTerms.Default, cancellationToken)
            .ConfigureAwait(false);

        // #2507: required — the aggregate enforces it too, but failing here keeps the error at the
        // boundary the caller can act on. #2093: it must also belong to the declared taxonomy —
        // previously any string was accepted (the slug never resolved to an element, silently
        // breaking the aura blend).
        if (string.IsNullOrWhiteSpace(command.Discipline))
            throw new InvalidOperationException("schedule.discipline_required");

        if (!_taxonomy.TryGetElement(command.Discipline, out _))
            throw new InvalidOperationException("schedule.discipline_unknown");

        var parts = await ResolvePartsAsync(command, cancellationToken).ConfigureAwait(false);

        // #4952/DEC-109 — a tenant-less slot has no studio hall to resolve and no default owner: the
        // caller must name the practitioner. Validated HERE, before any lookup, so the domain's own
        // schedule.slot_owner_required/venueless_slot_requires_practitioner_owner guards are
        // defense-in-depth, not the only gate.
        // A named organiser satisfies the owner requirement on its own (DEC-249 item 6): the wizard may send
        // one without a CreatedByActorId.
        if (command.TenantId is null && command.CreatedByActorId is null && command.Organizer is null)
            throw new InvalidOperationException("schedule.slot_owner_required");

        Domain.Entities.Hall? hall = null;
        // The organiser, when named, is the owner (above); otherwise the venue/lease branches below resolve it
        // exactly as before. `??=` leaves the organiser's owner untouched and skips the legacy lookups.
        SlotOwner? owner = organiserOwner;
        if (command.TenantId is { } onlineTenantId && command.Format == ClassFormat.Online)
        {
            // #6978 — the link is the venue: no space is resolved, and naming one is refused rather than
            // silently dropped. The studio owns its own online class; a host lease is hall-scoped, so there
            // is none to look up. Only a named instructor can still double-book.
            if (command.HallId is not null)
                throw new InvalidOperationException("schedule.online_class_has_no_venue");

            // A class with parts checks each leader against THEIR part's window below, not the whole class (DEC-229 item 3, owner 2026-10-28).
            if (command.InstructorId is not null && parts is null)
                await SlotAvailabilityGuard.EnsureAvailableAsync(
                    _repository, onlineTenantId, command.StartUtc, command.EndUtc, hallId: null, command.InstructorId,
                    excludeSlotId: null, cancellationToken).ConfigureAwait(false);

            owner ??= SlotOwner.Studio(onlineTenantId);
        }
        else if (command.TenantId is { } placeTenantId && command.HallId is null && NamesAddress(command))
        {
            // DEC-229 item 4 — a studio's class at an address, with no hall: no space is resolved, so no hall double-booking or
            // rental closure applies (both are hall-scoped). Only a named instructor can still double-book.
            if (command.InstructorId is not null && parts is null)
                await SlotAvailabilityGuard.EnsureAvailableAsync(
                    _repository, placeTenantId, command.StartUtc, command.EndUtc, hallId: null, command.InstructorId,
                    excludeSlotId: null, cancellationToken).ConfigureAwait(false);

            owner ??= SlotOwner.Studio(placeTenantId);
        }
        else if (command.TenantId is { } tenantId)
        {
            hall = await ResolveSpaceAsync(tenantId, command.HallId, cancellationToken).ConfigureAwait(false);

            // #3352 — refuse a hall/instructor already committed to another overlapping, non-cancelled class.
            await SlotAvailabilityGuard.EnsureAvailableAsync(
                _repository, tenantId, command.StartUtc, command.EndUtc, hall.Id, parts is null ? command.InstructorId : null,
                excludeSlotId: null, cancellationToken).ConfigureAwait(false);

            owner ??= await ResolveOwnerAsync(command, tenantId, hall.Id, cancellationToken).ConfigureAwait(false);

            // D16-R6 — with the own schedule not winning, a confirmed rental closes its window to the studio's OWN class (not to the teacher's inside it).
            await HallRentalClosureGuard.EnsureOpenAsync(_closure, owner, tenantId, hall.Id, command.StartUtc, command.EndUtc, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            // No tenant, no venue: nothing to check for double-booking here (SlotAvailabilityGuard's
            // known, separately tracked gap — #4952 scope note) and no grant to look up. The caller
            // already named the owner via the organiser or CreatedByActorId (checked above).
            owner ??= SlotOwner.Practitioner(command.CreatedByActorId!.Value);
        }

        // D49-D8 (#7669) — the discipline of each part, or of the class with none, is one of its leader's own; asked of the class's OWNER now that it is known.
        await TeacherOwnDisciplineGuard.EnsureAsync(
            _flags, _ownDisciplines, _roster, owner ?? SlotOwner.Studio(command.TenantId!.Value), command.TenantId,
            parts is { Count: > 0 } ? parts.Select(p => ((string?)p.Discipline, p.LeaderId)) : [(command.Discipline, command.InstructorId)],
            cancellationToken).ConfigureAwait(false);

        // DEC-229 item 3 (owner 2026-10-28) — a leader is committed for the window of THEIR part, not for the whole class: someone who leads only the
        // last half hour is free before it. The hall was checked for the whole class above, so the window check names the person alone.
        if (parts is not null && command.TenantId is { } partsTenant)
        {
            var windowStart = command.StartUtc;
            foreach (var part in parts)
            {
                var windowEnd = windowStart.AddMinutes(part.Minutes);
                if (part.LeaderId is { } leader)
                    await SlotAvailabilityGuard.EnsureAvailableAsync(
                        _repository, partsTenant, windowStart, windowEnd, hallId: null, leader,
                        excludeSlotId: null, cancellationToken).ConfigureAwait(false);

                windowStart = windowEnd;
            }
        }

        var slot = ScheduleSlot.Create(
            command.TenantId,
            command.Title,
            new TimeRange(command.StartUtc, command.EndUtc),
            command.Capacity,
            command.Discipline,
            hall?.Id,
            command.InstructorId,
            hallCapacity: hall?.Capacity,
            priceKopecks: command.PriceKopecks,
            description: command.Description,
            coverImageUrl: command.CoverImageUrl,
            eventType: command.EventType,
            location: command.Location ?? hall?.Name,
            ownedBy: owner,
            organisedBy: command.Organizer,
            geoLocation: command.GeoLocation,
            byInvitation: command.ByInvitation,
            format: command.Format,
            meetingLink: command.MeetingLink,
            paymentTerms: command.PaymentTerms,
            parts: parts,
            slotId: command.SlotId is { } named ? new ScheduleSlotId(named) : null);

        slot.SetWhatToBring(command.WhatToBring);
        slot.ApplyLowAttendanceRule(command.MinBookings, command.RemindBelow);
        slot.SetAudiences(command.Audiences ?? []);
        if (command.Confidential)
            slot.SetConfidential(true, leaderOwnsTheData: slot.Owner.Kind == SlotOwnerKind.Practitioner, hasBookings: false);
        await ConfidentialDefaultStamp.ApplyAsync(slot, _confidentialDefaults, cancellationToken).ConfigureAwait(false);

        if (command.OpenForBooking)
            slot.OpenBooking();

        await _repository.AddAsync(slot, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return ScheduleSlotDto.From(slot);
    }

    // DEC-229 item 3 (#7345) — the boundary half of the parts rules (taxonomy, roster); see SlotPartsResolver.
    private Task<IReadOnlyList<SlotPart>?> ResolvePartsAsync(CreateScheduleSlotCommand command, CancellationToken cancellationToken)
        => SlotPartsResolver.ResolveAsync(command.Parts, command.TenantId, _taxonomy, _roster, cancellationToken);

    // DEC-094 rule 2 (#4626) — see HostLeaseOwnership for the shared rule; CreateSlotSeriesCommand
    // resolves the same way, once, for the whole series.
    private Task<SlotOwner?> ResolveOwnerAsync(
        CreateScheduleSlotCommand command, TenantId tenantId, HallId hallId, CancellationToken cancellationToken)
        => HostLeaseOwnership.ResolveAsync(_grants, tenantId, hallId, command.CreatedByActorId, cancellationToken);

    private static bool NamesAddress(CreateScheduleSlotCommand command) =>
        command.GeoLocation is not null || !string.IsNullOrWhiteSpace(command.Location);

    // The named space, or the studio's own. A studio always has at least one (created with it, #2534) —
    // if it somehow has none, say so plainly rather than silently creating a class that happens nowhere.
    private async Task<Domain.Entities.Hall> ResolveSpaceAsync(
        TenantId tenantId, HallId? hallId, CancellationToken cancellationToken)
    {
        if (hallId is { } id)
            return await _halls.FindAsync(id, tenantId, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("schedule.hall_not_found");

        var spaces = await _halls.GetByTenantAsync(tenantId, cancellationToken).ConfigureAwait(false);
        return spaces.Count > 0
            ? spaces[0]
            : throw new InvalidOperationException("schedule.studio_has_no_space");
    }
}

// #3351 — the seed-only counterpart of CreateScheduleSlotCommand. #2836's create-side backdating was
// superseded (owner ruling 2026-07-28): a live user create now refuses a past start, because a
// past-started class is unbookable everywhere else anyway. But demo seeding still legitimately needs to
// produce a slot representing a class that already happened (DemoTeacherRegularCycleScenario's
// "conducted yesterday" fixture, #2599) — this is that route, named for exactly what it does so it is
// never mistaken for a second live-create path. Same shape and validation as CreateScheduleSlotCommand;
// the only difference is calling ScheduleSlot.CreateHistoricalFixture instead of ScheduleSlot.Create.
public sealed record CreateHistoricalScheduleSlotCommand(
    // #4952 — nullable for compile-time consistency with ScheduleSlot; no venue-less seed producer wires
    // this path yet (out of this issue's scope, per the domain design report).
    TenantId? TenantId,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    int Capacity,
    string Discipline,
    HallId? HallId = null,
    StudioInstructorId? InstructorId = null,
    long? PriceKopecks = null,
    string? Description = null,
    string? CoverImageUrl = null,
    // DEC-229 item 3 / DEC-384 (#7345) — the class as parts, as CreateScheduleSlotCommand.Parts; null = a class with no parts given. A seed producer of a class that already happened.
    IReadOnlyList<SlotPartInput>? Parts = null);

public sealed class CreateHistoricalScheduleSlotHandler
{
    private readonly IScheduleSlotRepository _repository;
    private readonly IHallRepository _halls;
    private readonly IDisciplineTaxonomyReader _taxonomy;
    private readonly IStudioInstructorRepository? _roster;

    // `roster` is optional so the existing construction sites keep compiling; a class with parts and no roster to check them against fails closed.
    public CreateHistoricalScheduleSlotHandler(
        IScheduleSlotRepository repository, IHallRepository halls, IDisciplineTaxonomyReader taxonomy, IStudioInstructorRepository? roster = null)
    {
        _repository = repository;
        _halls = halls;
        _taxonomy = taxonomy;
        _roster = roster;
    }

    public async Task<ScheduleSlotDto> HandleAsync(
        CreateHistoricalScheduleSlotCommand command,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(command.Discipline))
            throw new InvalidOperationException("schedule.discipline_required");

        if (!_taxonomy.TryGetElement(command.Discipline, out _))
            throw new InvalidOperationException("schedule.discipline_unknown");

        // #4952 — this fixture producer has no venue-less caller yet (out of scope); require a tenant.
        var tenantId = command.TenantId
            ?? throw new InvalidOperationException("schedule.hall_requires_tenant");

        Domain.Entities.Hall hall;
        if (command.HallId is { } id)
        {
            hall = await _halls.FindAsync(id, tenantId, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("schedule.hall_not_found");
        }
        else
        {
            var spaces = await _halls.GetByTenantAsync(tenantId, cancellationToken).ConfigureAwait(false);
            hall = spaces.Count > 0 ? spaces[0] : throw new InvalidOperationException("schedule.studio_has_no_space");
        }

        var parts = await SlotPartsResolver.ResolveAsync(command.Parts, tenantId, _taxonomy, _roster, cancellationToken).ConfigureAwait(false);

        var slot = ScheduleSlot.CreateHistoricalFixture(
            tenantId,
            command.Title,
            new TimeRange(command.StartUtc, command.EndUtc),
            command.Capacity,
            command.Discipline,
            hall.Id,
            command.InstructorId,
            hallCapacity: hall.Capacity,
            priceKopecks: command.PriceKopecks,
            description: command.Description,
            coverImageUrl: command.CoverImageUrl,
            location: hall.Name,
            parts: parts);

        await _repository.AddAsync(slot, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return ScheduleSlotDto.From(slot);
    }
}
