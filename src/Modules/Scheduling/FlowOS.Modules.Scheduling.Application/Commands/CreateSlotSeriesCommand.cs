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

// #2171: create a recurring series of slots from a first occurrence + a recurrence pattern. Ends by
// EITHER an UntilUtc date OR an OccurrenceCount (exactly one; count wins if both supplied). Every
// generated slot is an ordinary ScheduleSlot sharing one freshly-minted RecurrenceGroupId.
public sealed record CreateSlotSeriesCommand(
    // #6480/DEC-109 — nullable, mirroring CreateScheduleSlotCommand: a venue-less (street/outdoor/pop-up,
    // DEC-107) series has no tenant at all. When null, CreatedByActorId is REQUIRED (the practitioner is
    // the only legal owner of a series with no studio to default to) and HallId must be null.
    TenantId? TenantId,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    int Capacity,
    RecurrenceFrequency Frequency,
    // #2507 — required: an untagged class reaches no student's feed (see CreateScheduleSlotCommand).
    string Discipline,
    DateTimeOffset? UntilUtc = null,
    int? OccurrenceCount = null,
    StudioInstructorId? InstructorId = null,
    // #2534 — the PLACE. Null resolves to the studio's default space (see CreateScheduleSlotCommand).
    HallId? HallId = null,
    long? PriceKopecks = null,
    string? Description = null,
    // #7476 — copied into every occurrence of the series.
    string? WhatToBring = null,
    // #2095 — the class cover image URL; every generated occurrence shares the one image.
    string? CoverImageUrl = null,
    // #3659 (owner ruling, variant 3) — same unconditional default as CreateScheduleSlotCommand: every
    // generated occurrence opens for booking immediately unless the host explicitly saved the series
    // as a draft.
    bool OpenForBooking = true,
    // #4626 / DEC-094 rule 2 / #5357 — same rule as CreateScheduleSlotCommand's CreatedByActorId, applied
    // ONCE for the whole series: a practitioner holding a live HostLease grant at creation time owns
    // every occurrence this command mints, not just the first. See HostLeaseOwnership.
    // #6480/DEC-109 — that HostLease-grant framing assumes a tenant to hold a grant against. When
    // TenantId is null there is no grant to look up: this becomes the sole and required source of
    // ownership, and every occurrence is owned by SlotOwner.Practitioner(CreatedByActorId), exactly as
    // CreateScheduleSlotCommand resolves its own tenant-less path.
    PlatformActorId? CreatedByActorId = null,
    // #6978 / DEC-163 slice 5 — an online series: every occurrence carries the one MeetingLink and no hall.
    // The Pro gate runs once, first, on the series' OWNER (the studio when a tenant is named, the
    // practitioner otherwise), exactly as CreateScheduleSlotCommand does for a single class.
    ClassFormat Format = ClassFormat.InPerson,
    string? MeetingLink = null,
    // DEC-250 (#7423) — the payment terms, resolved once and copied unchanged onto every occurrence of the
    // series (D21-P3: "a series copies the terms"). Null = the default.
    PaymentTerms? PaymentTerms = null,
    // #7431 — the address of a venue-less in-person series (the event wizard's «особисто»): the display string every occurrence carries, as CreateScheduleSlotCommand's
    // own Location does for a single class. Null keeps today's behaviour (the hall's name, or nothing). The point is optional and shared by the occurrences.
    string? Location = null,
    GeoCoordinates? GeoLocation = null,
    // D52-G1 (#9684) — the days are picked, not derived: the exact starts of the series, one per class, all at the one time of day the host chose. When set, it REPLACES the
    // rule: Frequency, OccurrenceCount and UntilUtc are not read, every class lasts EndUtc − StartUtc, and the same checks run on each class as on a rule-made series.
    IReadOnlyList<DateTimeOffset>? ExplicitStartsUtc = null,
    // D52-B1 (#10300) — copied unchanged onto every occurrence; each is checked on its own. Null = off.
    MinBookingsRule? MinBookings = null,
    // #13155 (D52-X104) — «Нагадати»: the minimum below which the leader is reminded; never together with MinBookings. Null = no reminder.
    int? RemindBelow = null,
    // #7673 — see CreateScheduleSlotCommand.Confidential; every class of the series gets it.
    bool Confidential = false,
    // «Для кого» (#7671): the audiences the class is for. Null is none.
    IReadOnlyList<string>? Audiences = null,
    // #7669 — the class as parts, as CreateScheduleSlotCommand.Parts; every class of the series gets them. Null = no parts given.
    IReadOnlyList<SlotPartInput>? Parts = null,
    // #13365 — the class the series is a copy of; see TeacherOwnDisciplineGuard.
    ScheduleSlotId? CopiedFrom = null);

public sealed class CreateSlotSeriesHandler
{
    // A sane upper bound so an until-date far in the future never generates an unbounded run (#2171).
    public const int MaxOccurrences = 52;

    private readonly IScheduleSlotRepository _repository;
    private readonly IHallRepository _halls;
    private readonly IDisciplineTaxonomyReader _taxonomy;
    private readonly IConfidentialClassDefaults? _confidentialDefaults;
    private readonly ILeasedHostGrantRepository _grants;
    private readonly IPlanQuotaQuery? _quota;
    private readonly INewPrepayClassGate? _prepayGate;
    private readonly ITeacherOwnDisciplinesReader? _ownDisciplines;
    private readonly IStudioInstructorRepository? _roster;
    private readonly IReleaseFlagGate? _flags;
    private readonly IScheduleTimeZone? _zone;
    private readonly IHallRentalClosure? _closure;

    // `quota` and `zone` are optional only so the existing construction sites keep compiling; DI always supplies them.
    // An online series with no quota query FAILS CLOSED (platform.pro_required) rather than skipping the gate.
    public CreateSlotSeriesHandler(
        IScheduleSlotRepository repository,
        IHallRepository halls,
        IDisciplineTaxonomyReader taxonomy,
        ILeasedHostGrantRepository grants,
        IPlanQuotaQuery? quota = null,
        IScheduleTimeZone? zone = null,
        IHallRentalClosure? closure = null,
        IConfidentialClassDefaults? confidentialDefaults = null,
        INewPrepayClassGate? prepayGate = null,
        ITeacherOwnDisciplinesReader? ownDisciplines = null,
        IStudioInstructorRepository? roster = null,
        IReleaseFlagGate? flags = null)
    {
        _ownDisciplines = ownDisciplines;
        _roster = roster;
        _flags = flags;
        _prepayGate = prepayGate;
        _confidentialDefaults = confidentialDefaults;
        _closure = closure;
        _repository = repository;
        _halls = halls;
        _taxonomy = taxonomy;
        _grants = grants;
        _quota = quota;
        _zone = zone;
    }

    public async Task<IReadOnlyList<ScheduleSlotDto>> HandleAsync(
        CreateSlotSeriesCommand command,
        CancellationToken cancellationToken)
    {
        // #2093: same taxonomy invariant as the single-slot create path.
        if (string.IsNullOrWhiteSpace(command.Discipline))
            throw new InvalidOperationException("schedule.discipline_required");

        if (!_taxonomy.TryGetElement(command.Discipline, out _))
            throw new InvalidOperationException("schedule.discipline_unknown");

        IReadOnlyList<DateTimeOffset>? picked = null;
        if (command.ExplicitStartsUtc is { } explicitStarts)
        {
            picked = PickedStarts(explicitStarts, _zone?.Zone ?? TimeZoneInfo.Utc);
        }
        else
        {
            if (!Enum.IsDefined(command.Frequency))
                throw new InvalidOperationException(DomainErrorCodes.Schedule.RecurrenceFrequencyInvalid);

            if (command.OccurrenceCount is null && command.UntilUtc is null)
                throw new InvalidOperationException(DomainErrorCodes.Schedule.RecurrenceEndRequired);

            if (command.OccurrenceCount is int count)
            {
                if (count < 1)
                    throw new InvalidOperationException(DomainErrorCodes.Schedule.RecurrenceCountInvalid);
                if (count > MaxOccurrences)
                    throw new InvalidOperationException(DomainErrorCodes.Schedule.RecurrenceCountExceedsMax);
            }

            // Count takes precedence; only validate the until-date when it is the sole terminator.
            if (command.OccurrenceCount is null && command.UntilUtc is DateTimeOffset until && until < command.StartUtc)
                throw new InvalidOperationException(DomainErrorCodes.Schedule.RecurrenceUntilBeforeStart);
        }

        // #6480/DEC-109 — same boundary validation as CreateScheduleSlotHandler, mirrored here: a
        // tenant-less series has no studio hall to resolve and no default owner, so the caller must name
        // the practitioner; and a named hall is meaningless with no tenant that owns it
        // (INV-SCH-005's "hall implies tenant"). Validated HERE, before any lookup, so the domain's own
        // schedule.slot_owner_required/hall_requires_tenant/venueless_slot_requires_practitioner_owner
        // guards are defense-in-depth, not the only gate.
        if (command.TenantId is null && command.CreatedByActorId is null)
            throw new InvalidOperationException("schedule.slot_owner_required");

        if (command.TenantId is null && command.HallId is not null)
            throw new InvalidOperationException("schedule.hall_requires_tenant");

        // #2534 — the space, named or the studio's own. Every occurrence is held in it.
        Domain.Entities.Hall? hall = null;
        SlotOwner? owner;
        if (command.TenantId is { } onlineTenantId && command.Format == ClassFormat.Online)
        {
            // #6978 — the link is the venue: no space is resolved, and naming one is refused rather than
            // silently dropped. The studio owns its own online series; a host lease is hall-scoped, so there
            // is none to look up.
            if (command.HallId is not null)
                throw new InvalidOperationException("schedule.online_class_has_no_venue");

            owner = SlotOwner.Studio(onlineTenantId);
        }
        else if (command.TenantId is { } tenantId)
        {
            if (command.HallId is { } namedHall)
            {
                hall = await _halls.FindAsync(namedHall, tenantId, cancellationToken).ConfigureAwait(false)
                    ?? throw new InvalidOperationException("schedule.hall_not_found");
            }
            else
            {
                var spaces = await _halls.GetByTenantAsync(tenantId, cancellationToken).ConfigureAwait(false);
                hall = spaces.Count > 0 ? spaces[0] : throw new InvalidOperationException("schedule.studio_has_no_space");
            }

            // #5357 — resolved ONCE, at creation time, for the whole series: the moment that matters is
            // "does this actor hold a live grant right now", not one AuthorisesAt check per future
            // occurrence (which CreateScheduleSlotCommand does not do either — see HostLeaseOwnership).
            owner = await HostLeaseOwnership
                .ResolveAsync(_grants, tenantId, hall.Id, command.CreatedByActorId, cancellationToken)
                .ConfigureAwait(false);
        }
        else
        {
            // No tenant, no venue: nothing to check for double-booking here (SlotAvailabilityGuard's
            // known, separately tracked gap — #4952 scope note, same as CreateScheduleSlotCommand) and no
            // grant to look up. The caller already named the owner via CreatedByActorId (checked above).
            owner = SlotOwner.Practitioner(command.CreatedByActorId!.Value);
        }

        var parts = await SlotPartsResolver.ResolveAsync(command.Parts, command.TenantId, _taxonomy, _roster, cancellationToken).ConfigureAwait(false);

        // D49-D8 (#7669) — once for the whole series, before the loop writes anything: the discipline is one of the leader's own.
        await TeacherOwnDisciplineGuard.EnsureAsync(
            _flags, _ownDisciplines, _roster, owner ?? SlotOwner.Studio(command.TenantId!.Value), command.TenantId, parts is { Count: > 0 } ? parts.Select(p => ((string?)p.Discipline, p.LeaderId)) : [(command.Discipline, command.InstructorId)], cancellationToken, _repository, command.CopiedFrom).ConfigureAwait(false);

        var groupId = Guid.NewGuid();
        var duration = command.EndUtc - command.StartUtc;
        var slots = new List<ScheduleSlot>();

        foreach (var start in picked ?? StartsOf(command.StartUtc, command.Frequency, command.OccurrenceCount, command.UntilUtc, _zone?.Zone))
        {
            // Anchor-relative, not chained: each occurrence is computed from the ORIGINAL start, not
            // from the previous occurrence. A monthly series anchored on the 31st chained through
            // AddMonths(1) repeatedly clamps into September (30 days) and NEVER recovers — every later
            // month, including the 31-day ones, permanently drifts to the 30th. Anchoring on the
            // original day each time only clamps where the calendar actually forces it (Sep 31 → 30)
            // and recovers on the next long month (Oct 30 → 31), matching what a host who picked "the
            // 31st" actually meant. Found live: deterministic, not flaky — reproduces every August.

            // #3352 — each generated occurrence is checked individually: a series can span months, and an
            // occurrence three weeks in may collide with something booked after the series was started.
            // #6978 — an online occurrence has no hall to double-book; only a named instructor can collide.
            if (command.Format.HasPlace() || (command.InstructorId is not null && parts is null))
                await SlotAvailabilityGuard.EnsureAvailableAsync(
                    _repository, command.TenantId, start, start + duration, hall?.Id, parts is null ? command.InstructorId : null,
                    excludeSlotId: null, cancellationToken).ConfigureAwait(false);
            if (parts is not null && command.TenantId is { } partsTenant)
                await SlotPartsResolver.EnsureLeadersFreeAsync(_repository, partsTenant, start, parts, excludeSlotId: null, cancellationToken).ConfigureAwait(false);

            // D16-R6 — every occurrence, like the availability above: a rental confirmed for week six closes week six.
            await HallRentalClosureGuard.EnsureOpenAsync(_closure, owner, command.TenantId, hall?.Id, start, start + duration, cancellationToken).ConfigureAwait(false);

            var slot = ScheduleSlot.Create(
                command.TenantId,
                command.Title,
                new TimeRange(start, start + duration),
                command.Capacity,
                command.Discipline,
                hall?.Id,
                command.InstructorId,
                recurrenceGroupId: groupId,
                hallCapacity: hall?.Capacity,
                priceKopecks: command.PriceKopecks,
                description: command.Description,
                coverImageUrl: command.CoverImageUrl,
                // #3330 — every occurrence this handler mints shares a RecurrenceGroupId, so it is always
                // Series; the aggregate's own guard would refuse any other value paired with one.
                eventType: ScheduleEventType.Series,
                location: command.Location ?? hall?.Name,
                ownedBy: owner,
                geoLocation: command.GeoLocation,
                format: command.Format,
                meetingLink: command.MeetingLink,
                paymentTerms: command.PaymentTerms,
                parts: parts);

            slot.SetWhatToBring(command.WhatToBring);
            slot.ApplyLowAttendanceRule(command.MinBookings, command.RemindBelow);
            slot.SetAudiences(command.Audiences ?? []);
            if (command.Confidential)
                slot.SetConfidential(true, leaderOwnsTheData: slot.Owner.Kind == SlotOwnerKind.Practitioner, hasBookings: false);
            await ConfidentialDefaultStamp.ApplyAsync(slot, _confidentialDefaults, cancellationToken).ConfigureAwait(false);
            slots.Add(slot);
        }

        // D52-X66b (2) — the same refusal for a teacher's new series that can only be paid online.
        await NewPrepayClassCheck
            .EnsureAllowedAsync(_prepayGate, command.TenantId is null ? command.CreatedByActorId : null, command.PaymentTerms ?? PaymentTerms.Default, cancellationToken)
            .ConfigureAwait(false);

        // #7341 / DEC-222 — an online series counts against its OWNER's weekly quota, every week of its window, before anything is written
        // (the series itself is built first only because its occurrences are what the weeks are taken from).
        if (command.Format.HasOnlinePart())
            await OnlineClassQuota
                .EnsureWithinAsync(
                    _quota, _repository, _zone?.Zone ?? TimeZoneInfo.Utc, command.TenantId, command.CreatedByActorId,
                    [.. slots.Select(s => s.ScheduledRange.StartUtc)], cancellationToken)
                .ConfigureAwait(false);

        // #4599 — a lone occurrence announces itself exactly as CreateScheduleSlotCommand's single slot
        // does; two or more open SILENTLY and the first raises ONE SlotSeriesOpened for the whole group,
        // so a studio's Telegram groups hear "N classes scheduled" instead of N separate messages.
        if (command.OpenForBooking)
        {
            var announceIndividually = slots.Count <= 1;

            foreach (var slot in slots)
                slot.OpenBooking(silent: !announceIndividually);

            if (!announceIndividually)
                slots[0].RaiseSeriesOpened(slots.Count);
        }

        foreach (var slot in slots)
            await _repository.AddAsync(slot, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return [.. slots.Select(ScheduleSlotDto.From)];
    }

    // D52-G1 — the picked days as the series' starts: earliest first (the first class is the one that announces the series), none missing, a DAY at most once (on the studio's
    // calendar — the day a person tapped, not the instant, so 10:00 and 11:00 of one day are the same day twice), at most the cap.
    internal static IReadOnlyList<DateTimeOffset> PickedStarts(IReadOnlyList<DateTimeOffset> picked, TimeZoneInfo zone)
    {
        if (picked.Count == 0)
            throw new InvalidOperationException(DomainErrorCodes.Schedule.RecurrenceDatesRequired);
        if (picked.Count > MaxOccurrences)
            throw new InvalidOperationException(DomainErrorCodes.Schedule.RecurrenceCountExceedsMax);
        if (picked.Select(s => DateOnly.FromDateTime(SlotSeries.LocalDateTime(s, zone))).Distinct().Count() != picked.Count)
            throw new InvalidOperationException(DomainErrorCodes.Schedule.RecurrenceDatesDuplicate);

        return [.. picked.OrderBy(s => s)];
    }

    // The starts a series will have: anchor-relative, ended by the count, else by the until-date, at most MaxOccurrences. The one rule — the save walks it and so does the
    // indicator «Ліміт» in the wizard, so what the indicator calls a taken week is the week the save refuses.
    public static IReadOnlyList<DateTimeOffset> StartsOf(
        DateTimeOffset anchor, RecurrenceFrequency frequency, int? occurrenceCount, DateTimeOffset? untilUtc, TimeZoneInfo? zone)
    {
        var starts = new List<DateTimeOffset>();
        for (var i = 0; i < MaxOccurrences; i++)
        {
            if (occurrenceCount is int c && i >= c)
                break;

            var start = Advance(anchor, frequency, i, zone);
            if (untilUtc is DateTimeOffset until && start > until)
                break;

            starts.Add(start);
        }

        return starts;
    }

    // Anchor-relative: occurrence i is computed from the ORIGINAL anchor, never from occurrence i-1.
    // On the STUDIO'S wall clock when it is known (#7317): «every Saturday at 18:00» is 18:00 on the studio's clock all year, so the step is taken on the local time and
    // converted back — counted in UTC a series created across a clock change drifted an hour from then on. With no studio clock (a bare construction site) the step is UTC.
    internal static DateTimeOffset Advance(DateTimeOffset anchor, RecurrenceFrequency frequency, int occurrenceIndex, TimeZoneInfo? zone)
    {
        if (frequency is not (RecurrenceFrequency.Weekly or RecurrenceFrequency.Monthly))
            throw new InvalidOperationException(DomainErrorCodes.Schedule.RecurrenceFrequencyInvalid);

        // The first class IS the anchor — the instant the person chose, even when it is the second of an hour that happens twice, which a round trip through local time would move.
        if (zone is null || occurrenceIndex == 0)
            return frequency == RecurrenceFrequency.Weekly ? anchor.AddDays(7 * occurrenceIndex) : anchor.AddMonths(occurrenceIndex);

        var local = SlotSeries.LocalDateTime(anchor, zone);
        return SlotSeries.ToUtc(frequency == RecurrenceFrequency.Weekly ? local.AddDays(7 * occurrenceIndex) : local.AddMonths(occurrenceIndex), zone);
    }
}
