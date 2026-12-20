// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// #6523 — TenantId is nullable so this same command serves a practitioner's OWN class too,
// the same shape DEC-109 already gave CreateScheduleSlotCommand: one aggregate operation, not a second
// command for the tenant-less case. On that path Instructor is not assigned and RequestingActorId carries the ownership
// check GetSlotForEditQuery's own null-tenant branch already states the reasoning for. A class with no studio names no hall; a class
// held in a RENTED hall (#11698, D52-X46) keeps its hall, or takes another of the same studio, only inside what the owner rents.
public sealed record UpdateScheduleSlotCommand(
    TenantId? TenantId,
    ScheduleSlotId SlotId,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    int Capacity,
    // #2507 — required on edit too: clearing a class's discipline would silently remove it from every
    // student's feed. Editing must not be a back door out of the create rule.
    string Discipline,
    // #2534 — the same for the PLACE: an edit that cleared it would put the class back to happening
    // nowhere. Null here means "keep resolving the studio's own space", not "no space".
    HallId? HallId = null,
    long? PriceKopecks = null,
    string? Description = null,
    // #2095 — the class cover image URL, resent whole on every save (same convention as Description):
    // the edit form carries the slot's current value forward, or the freshly uploaded one, or null to
    // clear it. Null/whitespace clears the image.
    string? CoverImageUrl = null,
    // #3261 — the assigned instructor. Nullable at the boundary (the domain field stays nullable, no
    // migration); the Web edit form enforces it as required. When provided and changed, the handler
    // reassigns via ScheduleSlot.AssignInstructor (DEC-031 substitution). Null = leave the current one.
    StudioInstructorId? InstructorId = null,
    // #3330 — Class ↔ Masterclass relabelling only; the aggregate refuses claiming or abandoning Series
    // (SetEventType). Null = leave the current type, matching the InstructorId convention above.
    ScheduleEventType? EventType = null,
    // #6523 — consulted ONLY when TenantId is null: the venue-less edit page's own caller, checked
    // against the slot's SlotOwner.Practitioner before anything is written. A tenant-scoped caller is
    // already authorized upstream (tenant-claim membership) and never needs to supply this.
    PlatformActorId? RequestingActorId = null,
    // #6978 / DEC-163 — what the edit form carried forward. Format is only CHECKED (it is fixed at creation,
    // INV-SCH-011): a differing value is refused, null = not stated. MeetingLink null = leave the current one;
    // a value equal to the current link is a no-op, so resubmitting a finished online class still saves.
    ClassFormat? Format = null,
    string? MeetingLink = null,
    // DEC-250 (#7423) — the payment terms to set, PAIRED with the Web-composition fact "this class already
    // has bookings" (Scheduling holds no booking state, DEC-250 K4). They are one optional value, not two
    // separate params, on purpose: a caller cannot state the terms without also stating the booking fact
    // that locks them, so the post-booking lock cannot be silently bypassed by forgetting a flag (the
    // compiler names every call site, the way #2507 made `discipline` required). Null = leave terms
    // unchanged; the handler calls SetPaymentTerms, which refuses a real change once HasBookings is true.
    (PaymentTerms Terms, bool HasBookings)? PaymentTerms = null,
    // #7476 — null = leave the current text; blank = clear it; otherwise replace it. Silent: an edit after bookings notifies nobody.
    string? WhatToBring = null,
    // D52-B1 (#10300) — null = leave the rule as it is; an edit with a null Rule switches it off; otherwise sets it. On a series edit every repeat gets it.
    MinBookingsEdit? MinBookings = null,
    // #7673 (D49-D12, D52-X10) — the leader's confidentiality switch: null = leave it; true/false sets it. Unlike the payment terms the booking fact is NOT the caller's: the handler reads it (ISlotBookedCountReader) and the
    // owner fact from the slot itself, so neither can be stated wrongly from a form. On a series edit every later repeat gets it; a repeat that has bookings refuses the switching off and is listed as a conflict of the series result, the others change.
    bool? Confidential = null,
    // «Для кого» (#7671): the audiences the class is for. Null leaves what the class has.
    IReadOnlyList<string>? Audiences = null,
    // #12684 — a new address for an in-person class with no hall; null keeps the stored one.
    string? Location = null,
    // D52-E6 (#7669) — the class's parts as the form holds them; null keeps the stored ones. Part 0 carries the command's Discipline and, when named, InstructorId;
    // the minutes add up to the class's length, so a compound class changes its length only together with them.
    IReadOnlyList<SlotPartInput>? Parts = null);

// #13155 (D52-X104) — the edit sets the whole rule: Rule (cancel), RemindBelow (remind) or neither (nothing); both is refused.
public sealed record MinBookingsEdit(MinBookingsRule? Rule, int? RemindBelow = null);

public sealed class UpdateScheduleSlotHandler
{
    private readonly IScheduleSlotRepository _repository;
    private readonly IHallRepository _halls;
    private readonly IStudioInstructorRepository _instructors;
    private readonly IPractitionerAvailabilityRepository _availability;
    private readonly IDisciplineTaxonomyReader _taxonomy;
    private readonly IConfidentialClassDefaults? _confidentialDefaults;
    private readonly TimeProvider _clock;
    private readonly IHallRentalClosure? _closure;
    private readonly ISlotBookedCountReader? _bookedCounts;
    private readonly ILeasedHostGrantRepository? _leases;
    private readonly INewPrepayClassGate? _prepayGate;
    private readonly ITeacherOwnDisciplinesReader? _ownDisciplines;
    private readonly IReleaseFlagGate? _flags;

    public UpdateScheduleSlotHandler(
        IScheduleSlotRepository repository,
        IHallRepository halls,
        IStudioInstructorRepository instructors,
        IPractitionerAvailabilityRepository availability,
        IDisciplineTaxonomyReader taxonomy,
        TimeProvider? clock = null,
        IHallRentalClosure? closure = null,
        ISlotBookedCountReader? bookedCounts = null,
        IConfidentialClassDefaults? confidentialDefaults = null,
        ILeasedHostGrantRepository? leases = null,
        INewPrepayClassGate? prepayGate = null,
        ITeacherOwnDisciplinesReader? ownDisciplines = null,
        IReleaseFlagGate? flags = null)
    {
        _ownDisciplines = ownDisciplines;
        _flags = flags;
        _prepayGate = prepayGate;
        _leases = leases;
        _confidentialDefaults = confidentialDefaults;
        _closure = closure;
        _bookedCounts = bookedCounts;
        _repository = repository;
        _halls = halls;
        _instructors = instructors;
        _availability = availability;
        _taxonomy = taxonomy;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<ScheduleSlotDto> HandleAsync(
        UpdateScheduleSlotCommand command,
        CancellationToken cancellationToken)
    {
        // #2507 + #2093: same invariants as create — required, and from the declared taxonomy.
        if (string.IsNullOrWhiteSpace(command.Discipline))
            throw new InvalidOperationException("schedule.discipline_required");

        if (!_taxonomy.TryGetElement(command.Discipline, out _))
            throw new InvalidOperationException("schedule.discipline_unknown");

        // Part 0 is the class (DEC-229 item 3), so a list that says otherwise is a caller who lost one of the two.
        var parts = await SlotPartsResolver.ResolveAsync(command.Parts, command.TenantId, _taxonomy, _instructors, cancellationToken).ConfigureAwait(false);
        if (parts is { Count: > 0 }
            && (!string.Equals(parts[0].Discipline?.Trim(), command.Discipline.Trim(), StringComparison.Ordinal)
                || (command.InstructorId is { } named && parts[0].LeaderId != named)))
            throw new InvalidOperationException("schedule.parts_disagree_with_slot");

        ScheduleSlot slot;
        FlowOS.Modules.Scheduling.Domain.Entities.Hall? hall = null;

        if (command.TenantId is { } tenantId)
        {
            slot = await _repository.FindAsync(command.SlotId, tenantId, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("schedule.slot_not_found");

            // The target space: the one named, or the class's current one. #2534 requires a STUDIO-hosted
            // class to have a space; DEC-109/INV-SCH-005 legalised a tenant-owned slot with NO hall at all
            // (a studio's own off-site event) — so "no hall" is no longer automatically an error here, only
            // "no hall AND the caller named one that doesn't exist" is.
            var hallId = command.HallId ?? slot.HallId;
            hall = hallId is { } targetHallId
                ? await _halls.FindAsync(targetHallId, tenantId, cancellationToken).ConfigureAwait(false)
                    ?? throw new InvalidOperationException("schedule.hall_not_found")
                : null;

            // #3352 — the same availability check create enforces, re-run on every edit: a time/hall/instructor
            // move can create the exact double-booking a create call would have been refused for. The instructor
            // is the target one (named, or the class's current) — the same resolution AssignInstructor uses below.
            var targetInstructorId = command.InstructorId ?? slot.InstructorId;
            // #6978 — an online class with no instructor has neither hall nor instructor to clash on; the
            // repository would otherwise match it against every other hall-less class of the studio.
            // With parts given, the hall is taken for the whole class and each leader for the window of their own part, as at creation.
            var wholeClassLeader = parts is null ? targetInstructorId : null;
            if (slot.Format != ClassFormat.Online || wholeClassLeader is not null)
                await SlotAvailabilityGuard.EnsureAvailableAsync(
                    _repository, tenantId, command.StartUtc, command.EndUtc, hall?.Id, wholeClassLeader,
                    excludeSlotId: slot.Id, cancellationToken).ConfigureAwait(false);

            // D16-R6 — only a MOVE (another time, another hall) takes a window; a title edit of a class that already sits there must still save.
            if (slot.Format != ClassFormat.Online
                && (slot.TimeRange is not { } current || current.StartUtc != command.StartUtc || current.EndUtc != command.EndUtc || hall?.Id != slot.HallId))
                await HallRentalClosureGuard.EnsureOpenAsync(_closure, slot.Owner, tenantId, hall?.Id, command.StartUtc, command.EndUtc, cancellationToken).ConfigureAwait(false);

            // #4480 — checked for the TARGET instructor (named, or the slot's current one, same resolution as
            // SlotAvailabilityGuard above) against the TARGET time range, unconditionally on every edit — not
            // only when the instructor changes. A code-review finding on this Feature's own PR caught the gap
            // this guards against: a time-only reschedule of an ALREADY-assigned practitioner into a range
            // they have since marked Unavailable must be refused exactly as surely as an explicit
            // reassignment into one (INV-SCH-004 says "hard block, no override path" — that has to mean every
            // door, not just the reassignment one). LinkedActorId is null for an unregistered/placeholder
            // roster entry (DEC-031), and so is a not-found lookup — neither case has a personal calendar to
            // check, and this handler has never validated instructor existence beyond what AssignInstructor
            // itself does (a bare FK, no existence guard), so this does not add a new one.
            var windowStart = command.StartUtc;
            foreach (var (leader, minutes) in LeaderWindows(parts, targetInstructorId, command))
            {
                var windowEnd = windowStart.AddMinutes(minutes);
                if (leader is { } leaderId)
                {
                    if (parts is not null)
                        await SlotAvailabilityGuard.EnsureAvailableAsync(
                            _repository, tenantId, windowStart, windowEnd, hallId: null, leaderId,
                            excludeSlotId: slot.Id, cancellationToken).ConfigureAwait(false);

                    var instructor = await _instructors.FindAsync(leaderId, tenantId, cancellationToken).ConfigureAwait(false);
                    await PractitionerAvailabilityGuard
                        .EnsureAvailableAsync(_availability, instructor?.LinkedActorId, new TimeRange(windowStart, windowEnd), cancellationToken)
                        .ConfigureAwait(false);
                }

                windowStart = windowEnd;
            }

        }
        else
        {
            // #6523 — a practitioner's own class. Ownership is re-asserted here, exactly as
            // GetSlotForEditQuery's own null-tenant branch does — the Web layer's own check (the edit page
            // never opens for a slot GetSlotForEditQuery already refused) is not trusted alone. A class with no studio is deliberately
            // NOT covered by SlotAvailabilityGuard's own double-booking check — that guard is tenant-scoped
            // by shape, and giving a venue-less practitioner the same cross-check against their OWN other
            // slots is a real, separate gap this issue does not close.
            slot = await _repository.FindByIdAsync(command.SlotId, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("schedule.slot_not_found");
            if (command.RequestingActorId is not { } actorId
                || slot.Owner.Kind != SlotOwnerKind.Practitioner
                || slot.Owner.Id != actorId.Value)
                throw new InvalidOperationException("schedule.slot_not_found");
            if (slot.TenantId is { } venue)
                hall = await RentedHallForAsync(slot, venue, actorId, command, cancellationToken).ConfigureAwait(false);
            else if (command.HallId is not null)
                throw new InvalidOperationException("schedule.hall_requires_tenant");
        }

        // INV-SCH-011 — refused before anything is written.
        if (command.Format is { } requestedFormat)
            slot.EnsureFormatUnchanged(requestedFormat);

        // The offer and the price are one pair (scheduling.discount_on_free_class): asked here with the values this edit will leave, so it does not matter which of the two is applied
        // first and a refusal leaves the class as it was.
        if (!slot.CreationPending)
            ScheduleSlot.EnsureDiscountMatchesPrice(command.PriceKopecks, command.PaymentTerms is { } pair ? pair.Terms : slot.PaymentTerms);

        // D52-X66b (2) — only a CHANGE to prepay-only is a new prepay class: a published one keeps being saved as it is.
        if (command.PaymentTerms is { } prepayEdit && prepayEdit.Terms.Timing == PaymentTiming.Prepay && slot.PaymentTerms.Timing != PaymentTiming.Prepay)
            await NewPrepayClassCheck
                .EnsureAllowedAsync(_prepayGate, slot.Owner.Kind == SlotOwnerKind.Practitioner ? new PlatformActorId(slot.Owner.Id) : null, prepayEdit.Terms, cancellationToken)
                .ConfigureAwait(false);

        // D49-D8 (#7669) — only a CHANGED discipline or a CHANGED leader is asked of the leader's list, so the time of an old class can still be corrected. The list asked is the one of the leader the class
        // will HAVE after this save (a named instructor replaces the current one, null leaves it), and the class's discipline is part 0's, whose leader is the class's.
        var leaderAfter = command.InstructorId ?? slot.InstructorId;
        IReadOnlyList<(string? Discipline, StudioInstructorId? Leader)> ownChecks = parts is { Count: > 0 }
            ? [.. parts.Where(p => !slot.EffectiveParts.Any(s => s.Discipline == p.Discipline.Trim() && s.LeaderId == p.LeaderId))
                .Select(p => ((string?)p.Discipline, p.LeaderId))]
            : !string.Equals(command.Discipline.Trim(), slot.Discipline, StringComparison.Ordinal) || leaderAfter != slot.InstructorId
                ? [(command.Discipline, leaderAfter)]
                : [];
        if (ownChecks.Count > 0)
            await TeacherOwnDisciplineGuard.EnsureAsync(
                _flags, _ownDisciplines, _instructors, slot.Owner, slot.TenantId, ownChecks, cancellationToken).ConfigureAwait(false);

        // #3067 — the aggregate refuses a MOVE of a class that has begun; an unchanged range passes through
        // untouched, so the details below can still be corrected on a past class.
        // Before the time, so what UpdateTimeRange and UpdateDetails tell the calendar is the new place.
        if (command.Location is { } address && address.Trim() != slot.Location)
            slot.ChangeAddress(address, _clock.GetUtcNow());

        slot.UpdateTimeRange(new TimeRange(command.StartUtc, command.EndUtc), _clock.GetUtcNow(), hall?.Name ?? slot.Location, parts);
        // #3330 — same "only if named and changed" shape as the instructor reassignment above: an
        // ordinary save with no type change must not re-run the aggregate's Series/RecurrenceGroupId
        // guard for nothing.
        var retypeTo = command.EventType is { } eventType && slot.EventType != eventType ? eventType : (ScheduleEventType?)null;

        // #6765 — the type and the seat count are checked against each other (INV-SCH-006), and one edit
        // may change both. Leaving Individual must retype BEFORE the seats grow; entering it must retype
        // AFTER they shrink to one. Either fixed order would refuse one of the two legal edits.
        var leavingIndividual = retypeTo is not null && slot.EventType == ScheduleEventType.Individual;
        if (leavingIndividual)
            slot.SetEventType(retypeTo!.Value);

        // #9039 — before anything is written, and only when the seats actually change (the count is a read of another module).
        if (_bookedCounts is not null && command.Capacity != slot.Capacity)
            slot.EnsureCapacityCoversBooked(command.Capacity, await _bookedCounts.CountAsync(slot.Id, cancellationToken).ConfigureAwait(false));

        slot.UpdateDetails(command.Title, command.Discipline, hall?.Id, command.Capacity, command.PriceKopecks, hall?.Capacity, command.Description, hall?.Name ?? slot.Location);
        slot.SetCoverImage(command.CoverImageUrl);
        if (command.WhatToBring is not null)
            slot.ChangeWhatToBring(command.WhatToBring, _clock.GetUtcNow());

        if (command.MeetingLink is { } link && slot.MeetingLink?.Value != link.Trim())
            slot.SetMeetingLink(link, _clock.GetUtcNow());

        if (retypeTo is not null && !leavingIndividual)
            slot.SetEventType(retypeTo.Value);

        // DEC-250 (#7423) — null leaves the terms unchanged; a real change is refused once the class has
        // bookings (the mutator's own no-op guard makes an unchanged resubmit silent).
        if (command.PaymentTerms is { } edit)
            slot.SetPaymentTerms(edit.Terms, edit.HasBookings);

        if (command.MinBookings is { } minBookings)
            slot.ApplyLowAttendanceRule(minBookings.Rule, minBookings.RemindBelow, _clock.GetUtcNow());

        // #7673 — R2: only a class whose data its leader owns (a practitioner-owned slot) may be confidential; R5: once anyone has booked, it cannot be switched off. An unreadable booking count reads as «has bookings» —
        // the safe side for the one direction that needs it.
        if (command.Confidential is { } confidential)
        {
            var hasBookings = confidential == slot.Confidential
                ? false
                : _bookedCounts is null || await _bookedCounts.CountAsync(slot.Id, cancellationToken).ConfigureAwait(false) > 0;
            slot.SetConfidential(confidential, leaderOwnsTheData: slot.Owner.Kind == SlotOwnerKind.Practitioner, hasBookings);
        }

        if (command.Audiences is { } audiences)
            slot.SetAudiences(audiences);

        // D52-X10b — an edit can change what the class is (its discipline, who it is for); the default only ever turns on here, never off.
        await ConfidentialDefaultStamp.ApplyAsync(slot, _confidentialDefaults, cancellationToken).ConfigureAwait(false);

        // #3261 — reassign the instructor only when one is named AND it actually changed, so an ordinary edit does not raise a spurious SlotInstructorAssigned event on
        // every save. A null InstructorId means "leave the current assignment" (a caller that does not manage the instructor at all). Deliberately the LAST mutation before
        // the end of the edit (review of #8145): the calls above can still refuse, and a refused class must not keep an instructor it was never successfully edited into —
        // the series edit carries on to the next class with the same tracked context, which would save it.
        if (command.TenantId is not null && command.InstructorId is { } instructorId && slot.InstructorId != instructorId)
            slot.AssignInstructor(instructorId);

        // #8129 — the end of the edit: ONE ClassTermsChanged for the whole of it, so the people booked into the class are told once even though the calls above can
        // raise ScheduleUpdated twice. Silent when no term (time, hall, price) moved.
        slot.ConcludeEdit(_clock.GetUtcNow());

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return ScheduleSlotDto.From(slot);
    }

    private static IEnumerable<(StudioInstructorId? Leader, int Minutes)> LeaderWindows(
        IReadOnlyList<SlotPart>? parts, StudioInstructorId? wholeClassLeader, UpdateScheduleSlotCommand command)
        => parts is null
            ? [(wholeClassLeader, (int)Math.Round((command.EndUtc - command.StartUtc).TotalMinutes))]
            : parts.Select(p => (p.LeaderId, p.Minutes));

    // #11698 (D52-X46) — a class the person holds in a rented hall: the studio is only its venue, so its owner edits it, and its time and hall stay inside what they rent.
    // The rental is asked only when the class MOVES (as the closure of a rented window is, D16-R6), so its words can still be corrected after the rental ended.
    private async Task<Domain.Entities.Hall?> RentedHallForAsync(
        ScheduleSlot slot, TenantId venue, PlatformActorId owner, UpdateScheduleSlotCommand command, CancellationToken cancellationToken)
    {
        var hall = (command.HallId ?? slot.HallId) is { } hallId
            ? await _halls.FindAsync(hallId, venue, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("schedule.hall_not_found")
            : null;
        var moves = slot.TimeRange is not { } current || current.StartUtc != command.StartUtc || current.EndUtc != command.EndUtc || hall?.Id != slot.HallId;
        if (!moves || hall is null)
            return hall;

        if (_leases is null)
            throw new InvalidOperationException("schedule.no_lease_for_hall");

        await LeasedHallCoverage
            .EnsureAsync(_halls, _leases, owner, new PlannedLeasedHall(venue, hall.Id), command.StartUtc, command.EndUtc, cancellationToken)
            .ConfigureAwait(false);
        await SlotAvailabilityGuard.EnsureAvailableAsync(
            _repository, venue, command.StartUtc, command.EndUtc, hall.Id, slot.InstructorId, excludeSlotId: slot.Id, cancellationToken).ConfigureAwait(false);
        await HallRentalClosureGuard.EnsureOpenAsync(_closure, slot.Owner, venue, hall.Id, command.StartUtc, command.EndUtc, cancellationToken).ConfigureAwait(false);
        return hall;
    }
}
