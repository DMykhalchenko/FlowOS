using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Domain;

public sealed class ScheduleSlotTests
{
    private static readonly HallId Space = HallId.New();

    private static TimeRange ValidRange() =>
        new(DateTimeOffset.UtcNow.AddHours(1), DateTimeOffset.UtcNow.AddHours(2));

    // #2507 — a class without a practice is nobody's class. Since the student's disciplines hard-filter
    // discovery (#2500), an untagged slot appears in no feed at all: it exists for no one, and the
    // teacher who created it is never told. 73 of 76 open slots were in exactly that state, invisible
    // only because discovery ignored disciplines entirely.
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithoutDiscipline_ThrowsDisciplineRequired(string discipline)
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            ScheduleSlot.Create(TenantId.New(), "Morning Yoga", ValidRange(), 10, discipline, Space));

        Assert.Equal("schedule.discipline_required", ex.Message);
    }

    // Editing must not be a back door out of the rule: clearing an existing class's discipline would
    // silently remove it from every student's feed.
    [Fact]
    public void UpdateDetails_WithoutDiscipline_ThrowsDisciplineRequired()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Morning Yoga", ValidRange(), 10, "Hatha", Space);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            slot.UpdateDetails("Morning Yoga", "  ", hallId: Space, capacity: 10, priceKopecks: null, hallCapacity: null));

        Assert.Equal("schedule.discipline_required", ex.Message);
        Assert.Equal("Hatha", slot.Discipline);
    }

    [Fact]
    public void Create_WithInvalidTimeRange_ThrowsInvariantError()
    {
        var tenantId = TenantId.New();
        var invalidRange = new TimeRange(DateTimeOffset.UtcNow.AddHours(2), DateTimeOffset.UtcNow);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            ScheduleSlot.Create(tenantId, "Morning Yoga", invalidRange, 10, "Hatha", Space));

        Assert.Equal("schedule.slot_invalid_time_range", ex.Message);
    }

    // #3351 — a past-started class is unbookable everywhere else in the domain (IsBookableAt,
    // Booking.Create, WaitlistEntry.Join), so Create refusing it too closes the one door that used to
    // produce an object the rest of the system already refused to work with (owner ruling 2026-07-28,
    // superseding #2836's create-side backdating).
    [Fact]
    public void Create_WithPastStart_ThrowsSlotStartInPast()
    {
        var past = new TimeRange(DateTimeOffset.UtcNow.AddHours(-1), DateTimeOffset.UtcNow.AddMinutes(-30));

        var ex = Assert.Throws<InvalidOperationException>(() =>
            ScheduleSlot.Create(TenantId.New(), "Morning Yoga", past, 10, "Hatha", Space));

        Assert.Equal("schedule.slot_start_in_past", ex.Message);
    }

    [Fact]
    public void Create_WithStartExactlyNow_ThrowsSlotStartInPast()
    {
        var now = DateTimeOffset.UtcNow;
        var range = new TimeRange(now, now.AddHours(1));

        var ex = Assert.Throws<InvalidOperationException>(() =>
            ScheduleSlot.Create(TenantId.New(), "Morning Yoga", range, 10, "Hatha", Space));

        Assert.Equal("schedule.slot_start_in_past", ex.Message);
    }

    // The seed-only door (DemoTeacherRegularCycleScenario's "conducted yesterday" fixture, #2599): same
    // validation as Create, no temporal guard — the one remaining legitimate producer of a past-started
    // slot, and it must stay reachable or the demo profile breaks.
    [Fact]
    public void CreateHistoricalFixture_WithPastStart_Succeeds()
    {
        var past = PastRange();

        var slot = ScheduleSlot.CreateHistoricalFixture(TenantId.New(), "Conducted", past, 8, "Hatha", Space);

        Assert.Equal(past, slot.TimeRange);
    }

    [Fact]
    public void CreateHistoricalFixture_StillEnforcesOtherInvariants()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            ScheduleSlot.CreateHistoricalFixture(TenantId.New(), "  ", PastRange(), 8, "Hatha", Space));

        Assert.Equal("schedule.slot_title_required", ex.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithEmptyTitle_ThrowsTitleRequired(string title)
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            ScheduleSlot.Create(TenantId.New(), title, ValidRange(), 10, "Hatha", Space));

        Assert.Equal("schedule.slot_title_required", ex.Message);
    }

    [Fact]
    public void Create_WithTitleTooLong_ThrowsTitleTooLong()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            ScheduleSlot.Create(TenantId.New(), new string('a', 121), ValidRange(), 10, "Hatha", Space));

        Assert.Equal("schedule.slot_title_too_long", ex.Message);
    }

    [Fact]
    public void Create_WithValidInputs_EmitsScheduleCreated()
    {
        var tenantId = TenantId.New();
        var range = ValidRange();

        var slot = ScheduleSlot.Create(tenantId, "Morning Vinyasa", range, 12, "Vinyasa", Space);

        var created = Assert.Single(slot.DomainEvents.OfType<ScheduleCreated>());
        Assert.Equal(tenantId, created.TenantId);
        Assert.Equal(12, created.Capacity);
        Assert.Equal("Morning Vinyasa", created.Title);
        Assert.Equal(range.StartUtc, created.StartUtc);
        Assert.Equal(range.EndUtc, created.EndUtc);
    }

    // TRC-INT-005/TRC-GOOGLE-CALENDAR-001 (#4409) — the Location-resolution mechanism this task chose:
    // a caller who has already resolved a Hall (CreateScheduleSlotHandler does, for hallCapacity) passes
    // its name through; the aggregate never queries for it itself.
    [Fact]
    public void Create_WithLocation_CarriesItOnScheduleCreated()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Morning Vinyasa", ValidRange(), 12, "Vinyasa", Space, location: "Studio A");

        var created = Assert.Single(slot.DomainEvents.OfType<ScheduleCreated>());
        Assert.Equal("Studio A", created.Location);
    }

    // A caller may supply no location — the event still needs a non-empty value, matching
    // the iCal feed's own "Online" fallback (ical-feed-blueprint.md) rather than an empty string.
    [Fact]
    public void Create_WithNoLocation_DefaultsToOnline()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Morning Vinyasa", ValidRange(), 12, "Vinyasa", Space);

        var created = Assert.Single(slot.DomainEvents.OfType<ScheduleCreated>());
        Assert.Equal("Online", created.Location);
    }

    // #6538 — the typed address is kept on the aggregate (trimmed) so the venue-less edit page can show it
    // read-only; a blank one stores null, never the event's "Online" display fallback.
    [Fact]
    public void Create_WithLocation_PersistsItTrimmed()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Morning Vinyasa", ValidRange(), 12, "Vinyasa", Space, location: "  Studio A ");

        Assert.Equal("Studio A", slot.Location);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public void Create_WithNoOrBlankLocation_PersistsNull(string? location)
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Morning Vinyasa", ValidRange(), 12, "Vinyasa", Space, location: location);

        Assert.Null(slot.Location);
    }

    [Fact]
    public void Create_WithBlankLocation_DefaultsToOnline()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Morning Vinyasa", ValidRange(), 12, "Vinyasa", Space, location: "   ");

        var created = Assert.Single(slot.DomainEvents.OfType<ScheduleCreated>());
        Assert.Equal("Online", created.Location);
    }

    [Fact]
    public void Create_TrimsTitle()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "  Yin Yoga  ", ValidRange(), 8, "Yin", Space);

        Assert.Equal("Yin Yoga", slot.Title);
    }

    [Fact]
    public void Create_WithDiscipline_PersistsSlug()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 8, discipline: "Ashtanga Mysore", hallId: Space);

        Assert.Equal("Ashtanga Mysore", slot.Discipline);
    }

    [Fact]
    public void Create_WithDiscipline_TrimsSlug()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 8, discipline: "  Yin  ", hallId: Space);

        Assert.Equal("Yin", slot.Discipline);
    }

    [Fact]
    public void Create_WithPrice_PersistsKopecks()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 8, "Hatha", Space, priceKopecks: 25000);

        Assert.Equal(25000, slot.PriceKopecks);
    }

    [Fact]
    public void Create_WithZeroPrice_IsAllowed()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 8, "Hatha", Space, priceKopecks: 0);

        Assert.Equal(0, slot.PriceKopecks);
    }

    [Fact]
    public void Create_WithoutPrice_IsNull()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 8, "Hatha", Space);

        Assert.Null(slot.PriceKopecks);
    }

    [Fact]
    public void Create_WithNegativePrice_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 8, "Hatha", Space, priceKopecks: -1));

        Assert.Equal("schedule.price_negative", ex.Message);
    }

    [Fact]
    public void Create_WithDescription_PersistsAndTrims()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 8, "Hatha", Space, description: "  A gentle morning practice.  ");

        Assert.Equal("A gentle morning practice.", slot.Description);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithoutDescription_IsNull(string? description)
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 8, "Hatha", Space, description: description);

        Assert.Null(slot.Description);
    }

    [Fact]
    public void Create_WithDescriptionTooLong_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 8, "Hatha", Space, description: new string('a', 2001)));

        Assert.Equal("schedule.slot_description_too_long", ex.Message);
    }

    // The 2000-char cap applies to the trimmed description — surrounding whitespace that pushes the raw
    // length over 2000 must not throw when the actual content fits.
    [Fact]
    public void Create_WithDescriptionExactly2000AfterTrim_Succeeds()
    {
        var content = new string('a', 2000);
        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 8, "Hatha", Space, description: "  " + content + "  ");

        Assert.Equal(content, slot.Description);
    }

    [Fact]
    public void Create_WithHall_CapacityWithinHall_Succeeds()
    {
        var hallId = HallId.New();

        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 8, "Hatha", hallId: hallId, hallCapacity: 10);

        Assert.Equal(hallId, slot.HallId);
        Assert.Equal(8, slot.Capacity);
    }

    [Fact]
    public void Create_WithHall_CapacityEqualsHall_Succeeds()
    {
        var hallId = HallId.New();

        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 10, "Hatha", hallId: hallId, hallCapacity: 10);

        Assert.Equal(hallId, slot.HallId);
    }

    [Fact]
    public void Create_WithHall_CapacityExceedsHall_ThrowsInvariantError()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 11, "Hatha", hallId: HallId.New(), hallCapacity: 10));

        Assert.Equal("schedule.slot_capacity_exceeds_hall", ex.Message);
    }

    // ── EnsureCapacityCoversBooked (#9039) ────────────────────────────────

    [Fact]
    public void EnsureCapacityCoversBooked_FewerSeatsThanBooked_Refuses()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 4, "Hatha", Space);

        var ex = Assert.Throws<InvalidOperationException>(() => slot.EnsureCapacityCoversBooked(2, 3));

        Assert.Equal("scheduling.capacity_below_booked", ex.Message);
    }

    [Theory]
    [InlineData(3, 3)]
    [InlineData(5, 3)]
    [InlineData(1, 0)]
    public void EnsureCapacityCoversBooked_SeatsEqualToOrAboveBooked_Passes(int seats, int booked)
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 4, "Hatha", Space);

        slot.EnsureCapacityCoversBooked(seats, booked);
    }

    // A class that was saved over its seats before the rule must still take a new title: only a change of the seats is judged.
    [Fact]
    public void EnsureCapacityCoversBooked_SeatsUnchanged_PassesEvenWhenAlreadyBelowBooked()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 2, "Hatha", Space);

        slot.EnsureCapacityCoversBooked(2, 3);
    }

    // ── UpdateDetails / UpdateTimeRange (#2173) ───────────────────────────

    [Fact]
    public void UpdateDetails_ChangesTitleDisciplineHallCapacityAndPrice()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Old", ValidRange(), 8, "Hatha", Space);
        var hallId = HallId.New();

        slot.UpdateDetails("New Title", "Yin", hallId, 12, 30000, hallCapacity: 20);

        Assert.Equal("New Title", slot.Title);
        Assert.Equal("Yin", slot.Discipline);
        Assert.Equal(hallId, slot.HallId);
        Assert.Equal(12, slot.Capacity);
        Assert.Equal(30000, slot.PriceKopecks);
    }

    [Fact]
    public void UpdateDetails_TrimsTitleAndDiscipline()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Old", ValidRange(), 8, "Hatha", Space);

        slot.UpdateDetails("  Flow  ", "  Yin  ", Space, 8, null, null);

        Assert.Equal("Flow", slot.Title);
        Assert.Equal("Yin", slot.Discipline);
    }

    [Fact]
    public void UpdateDetails_EmptyTitle_ThrowsTitleRequired()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Old", ValidRange(), 8, "Hatha", Space);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            slot.UpdateDetails("   ", "Hatha", Space, 8, null, null));

        Assert.Equal("schedule.slot_title_required", ex.Message);
    }

    [Fact]
    public void UpdateDetails_ZeroCapacity_ThrowsCapacityInvalid()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Old", ValidRange(), 8, "Hatha", Space);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            slot.UpdateDetails("Flow", "Hatha", Space, 0, null, null));

        Assert.Equal("schedule.capacity_invalid", ex.Message);
    }

    [Fact]
    public void UpdateDetails_CapacityExceedsHall_ThrowsInvariantError()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Old", ValidRange(), 8, "Hatha", Space);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            slot.UpdateDetails("Flow", "Hatha", HallId.New(), 11, null, hallCapacity: 10));

        Assert.Equal("schedule.slot_capacity_exceeds_hall", ex.Message);
    }

    [Fact]
    public void UpdateDetails_ChangesDescription_AndTrims()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Old", ValidRange(), 8, "Hatha", Space);

        slot.UpdateDetails("Flow", "Hatha", Space, 8, null, null, "  Updated blurb.  ");

        Assert.Equal("Updated blurb.", slot.Description);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void UpdateDetails_ClearsDescriptionToNull(string? description)
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Old", ValidRange(), 8, "Hatha", Space, description: "Original blurb");

        slot.UpdateDetails("Flow", "Hatha", Space, 8, null, null, description);

        Assert.Null(slot.Description);
    }

    [Fact]
    public void UpdateDetails_DescriptionExactly2000AfterTrim_Succeeds()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Old", ValidRange(), 8, "Hatha", Space);
        var content = new string('a', 2000);

        slot.UpdateDetails("Flow", "Hatha", Space, 8, null, null, "  " + content + "  ");

        Assert.Equal(content, slot.Description);
    }

    [Fact]
    public void UpdateDetails_DescriptionTooLong_Throws()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Old", ValidRange(), 8, "Hatha", Space);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            slot.UpdateDetails("Flow", "Hatha", Space, 8, null, null, new string('a', 2001)));

        Assert.Equal("schedule.slot_description_too_long", ex.Message);
    }

    [Fact]
    public void UpdateDetails_NegativePrice_ThrowsPriceNegative()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Old", ValidRange(), 8, "Hatha", Space);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            slot.UpdateDetails("Flow", "Hatha", Space, 8, -1, null));

        Assert.Equal("schedule.price_negative", ex.Message);
    }

    [Fact]
    public void UpdateDetails_WhenCancelled_ThrowsCancelledError()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Old", ValidRange(), 8, "Hatha", Space);
        slot.Cancel("ops.cancelled", DateTimeOffset.UtcNow);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            slot.UpdateDetails("Flow", "Hatha", Space, 8, null, null));

        Assert.Equal("schedule.class_cancelled", ex.Message);
    }

    [Fact]
    public void UpdateTimeRange_WhenCancelled_ThrowsCancelledError()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Old", ValidRange(), 8, "Hatha", Space);
        slot.Cancel("ops.cancelled", DateTimeOffset.UtcNow);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            slot.UpdateTimeRange(ValidRange(), DateTimeOffset.UtcNow));

        Assert.Equal("schedule.class_cancelled", ex.Message);
    }

    // ── #7307 (DEC-201 D13-R5) — OriginalStart: the start the attendees were first told ──────

    // ValidRange() reads the clock on every call, so two calls are two different ranges: shift one captured range instead.
    private static TimeRange Shifted(TimeRange range, int hours) => new(range.StartUtc.AddHours(hours), range.EndUtc.AddHours(hours));

    [Fact]
    public void OriginalStart_IsNullOnASlotThatWasNeverMoved()
    {
        var original = ValidRange();
        var slot = ScheduleSlot.Create(TenantId.New(), "Old", original, 8, "Hatha", Space);
        slot.OpenBooking();

        slot.UpdateTimeRange(original, DateTimeOffset.UtcNow);

        Assert.Null(slot.OriginalStart);
    }

    [Fact]
    public void UpdateTimeRange_FirstMoveOfAnOpenSlot_RecordsTheStartPeopleHadAndCarriesItOnTheEvent()
    {
        var original = ValidRange();
        var slot = ScheduleSlot.Create(TenantId.New(), "Old", original, 8, "Hatha", Space);
        slot.OpenBooking();
        slot.ClearDomainEvents();

        slot.UpdateTimeRange(Shifted(original, 2), DateTimeOffset.UtcNow);

        Assert.Equal(original.StartUtc, slot.OriginalStart);
        var updated = Assert.IsType<ScheduleUpdated>(Assert.Single(slot.DomainEvents));
        Assert.Equal(original.StartUtc, updated.OriginalStart);
    }

    [Fact]
    public void UpdateTimeRange_RepeatMove_KeepsTheFirstOriginalStart()
    {
        var original = ValidRange();
        var slot = ScheduleSlot.Create(TenantId.New(), "Old", original, 8, "Hatha", Space);
        slot.OpenBooking();

        slot.UpdateTimeRange(Shifted(original, 2), DateTimeOffset.UtcNow);
        slot.UpdateTimeRange(Shifted(original, 5), DateTimeOffset.UtcNow);

        Assert.Equal(original.StartUtc, slot.OriginalStart);
        Assert.Equal(Shifted(original, 5).StartUtc, slot.TimeRange!.Value.StartUtc);
    }

    [Fact]
    public void UpdateTimeRange_OnADraft_DoesNotSetOriginalStart()
    {
        var original = ValidRange();
        var slot = ScheduleSlot.CreateDraft(TenantId.New(), "Чернетка", timeRange: original, capacity: 8, discipline: "Hatha");

        slot.UpdateTimeRange(Shifted(original, 2), DateTimeOffset.UtcNow);

        Assert.Equal(ScheduleSlotStatus.Draft, slot.Status);
        Assert.Null(slot.OriginalStart);
    }

    [Fact]
    public void UpdateTimeRange_OnACancelledSlot_IsRefusedAndLeavesOriginalStartUnset()
    {
        var original = ValidRange();
        var slot = ScheduleSlot.Create(TenantId.New(), "Old", original, 8, "Hatha", Space);
        slot.Cancel("ops.cancelled", DateTimeOffset.UtcNow);

        Assert.Throws<InvalidOperationException>(() => slot.UpdateTimeRange(Shifted(original, 2), DateTimeOffset.UtcNow));

        Assert.Null(slot.OriginalStart);
    }

    // ── #3067 — a class that has begun is a record of what happened ──────
    //
    // The rule is not "past classes are frozen" but the narrower one: fields OTHER AGGREGATES point at
    // freeze once the class starts. StartUtc is such an anchor — the attendance occurrence, its bookings,
    // and the 24h reflection window all hang off it — so moving it after the fact silently relocates data
    // other modules already reference. A title nobody else reads stays editable, because fixing a typo
    // repairs the record's description while moving the time falsifies when it happened.

    private static TimeRange PastRange() =>
        new(DateTimeOffset.UtcNow.AddHours(-3), DateTimeOffset.UtcNow.AddHours(-2));

    [Fact]
    public void UpdateTimeRange_MovingAClassThatAlreadyStarted_IsRefused()
    {
        var past = PastRange();
        var slot = ScheduleSlot.CreateHistoricalFixture(TenantId.New(), "Conducted", past, 8, "Hatha", Space);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            slot.UpdateTimeRange(new TimeRange(past.StartUtc.AddHours(1), past.EndUtc.AddHours(1)), DateTimeOffset.UtcNow));

        Assert.Equal("schedule.slot_already_started", ex.Message);
    }

    // THE TRAP, and the reason this guard is not simply "is the slot past" (flagged by Tesseract before it
    // shipped): the edit form posts EVERY field, the unmodified time included. A guard that refused any
    // UpdateTimeRange call on a past slot would fail an innocent title correction with a time error — and
    // that would arrive later as its own bug report, about being unable to fix a typo. An unchanged range
    // must be a silent no-op.
    [Fact]
    public void UpdateTimeRange_ResubmittingTheSameRangeOnAPastClass_IsAllowed()
    {
        var past = PastRange();
        var slot = ScheduleSlot.CreateHistoricalFixture(TenantId.New(), "Conducted", past, 8, "Hatha", Space);

        slot.UpdateTimeRange(past, DateTimeOffset.UtcNow);

        Assert.Equal(past, slot.TimeRange);
    }

    // #3230 — a cancellation is a mutation other aggregates depend on (it refunds bookings, promotes the
    // waitlist, rewrites what happened), so like the time freeze it is refused once the class has begun. The
    // sibling of UpdateTimeRange_MovingAClassThatAlreadyStarted.
    [Fact]
    public void Cancel_OnAClassThatAlreadyStarted_IsRefused()
    {
        var slot = ScheduleSlot.CreateHistoricalFixture(TenantId.New(), "Conducted", PastRange(), 8, "Hatha", Space);

        var ex = Assert.Throws<InvalidOperationException>(() => slot.Cancel("ops.cancelled", DateTimeOffset.UtcNow));

        Assert.Equal("schedule.slot_already_started", ex.Message);
    }

    [Fact]
    public void Cancel_BeforeTheClassStarts_Succeeds()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Upcoming", ValidRange(), 8, "Hatha", Space);

        slot.Cancel("ops.cancelled", DateTimeOffset.UtcNow);

        Assert.Equal(ScheduleSlotStatus.Cancelled, slot.Status);
    }

    // The companion to the above: the details of a past class remain correctable. Without this, the guard
    // could pass every refusal test while having quietly frozen the whole record.
    [Fact]
    public void UpdateDetails_OnAClassThatAlreadyStarted_StillCorrectsTheRecord()
    {
        var slot = ScheduleSlot.CreateHistoricalFixture(TenantId.New(), "Tyop", PastRange(), 8, "Hatha", Space);

        slot.UpdateDetails("Typo fixed", "Hatha", Space, 8, null, null);

        Assert.Equal("Typo fixed", slot.Title);
    }

    [Fact]
    public void UpdateTimeRange_MovingAFutureClass_IsStillAllowed()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Upcoming", ValidRange(), 8, "Hatha", Space);
        var moved = new TimeRange(DateTimeOffset.UtcNow.AddDays(2), DateTimeOffset.UtcNow.AddDays(2).AddHours(1));

        slot.UpdateTimeRange(moved, DateTimeOffset.UtcNow);

        Assert.Equal(moved, slot.TimeRange);
    }

    // TRC-INT-005/TRC-GOOGLE-CALENDAR-001 (#4438) — the calendar-sync outbox consumer's only signal that
    // a synced session moved. Must fire on an ACTUAL move only — the trap
    // UpdateTimeRange_ResubmittingTheSameRangeOnAPastClass_IsAllowed already guards against a no-op
    // resubmission, and a needless Google update would be the same mistake one layer up.
    [Fact]
    public void UpdateTimeRange_MovingAFutureClass_RaisesScheduleUpdated()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Upcoming", ValidRange(), 8, "Hatha", Space);
        slot.ClearDomainEvents();
        var moved = new TimeRange(DateTimeOffset.UtcNow.AddDays(2), DateTimeOffset.UtcNow.AddDays(2).AddHours(1));

        slot.UpdateTimeRange(moved, DateTimeOffset.UtcNow, "Studio B");

        var updated = Assert.Single(slot.DomainEvents.OfType<ScheduleUpdated>());
        Assert.Equal("Upcoming", updated.Title);
        Assert.Equal(moved.StartUtc, updated.StartUtc);
        Assert.Equal(moved.EndUtc, updated.EndUtc);
        Assert.Equal("Studio B", updated.Location);
    }

    [Fact]
    public void UpdateTimeRange_ResubmittingTheSameRange_RaisesNoScheduleUpdated()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Upcoming", ValidRange(), 8, "Hatha", Space);
        slot.ClearDomainEvents();

        slot.UpdateTimeRange(slot.ScheduledRange, DateTimeOffset.UtcNow, "Studio B");

        Assert.Empty(slot.DomainEvents.OfType<ScheduleUpdated>());
    }

    [Fact]
    public void UpdateDetails_RaisesScheduleUpdated_WithCurrentTimeRangeAndResolvedLocation()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Old", ValidRange(), 8, "Hatha", Space);
        slot.ClearDomainEvents();

        slot.UpdateDetails("New Title", "Yin", Space, 8, null, null, location: "Studio B");

        var updated = Assert.Single(slot.DomainEvents.OfType<ScheduleUpdated>());
        Assert.Equal("New Title", updated.Title);
        Assert.Equal(slot.ScheduledRange.StartUtc, updated.StartUtc);
        Assert.Equal(slot.ScheduledRange.EndUtc, updated.EndUtc);
        Assert.Equal("Studio B", updated.Location);
    }

    // Mirrors CreateCore's own fallback (#4409) — a null/blank location resolves to "Online" rather than
    // reaching the outbox consumer as a blank string.
    [Fact]
    public void UpdateDetails_WithNoLocation_ResolvesToOnline()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Old", ValidRange(), 8, "Hatha", Space);
        slot.ClearDomainEvents();

        slot.UpdateDetails("New Title", "Yin", Space, 8, null, null);

        var updated = Assert.Single(slot.DomainEvents.OfType<ScheduleUpdated>());
        Assert.Equal("Online", updated.Location);
    }

    // #4598 — sibling of UpdateTimeRange_ResubmittingTheSameRange_RaisesNoScheduleUpdated: the edit form
    // resubmits every field, unchanged, so saving without touching anything must not push a needless
    // ScheduleUpdated to the Google Calendar and studio-group-announcement consumers.
    [Fact]
    public void UpdateDetails_ResubmittingUnchangedFields_RaisesNoScheduleUpdated()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Same", ValidRange(), 8, "Hatha", Space, description: "Blurb");
        slot.ClearDomainEvents();

        slot.UpdateDetails("Same", "Hatha", Space, 8, null, null, "Blurb");

        Assert.Empty(slot.DomainEvents.OfType<ScheduleUpdated>());
    }

    [Fact]
    public void OpenBooking_WhenCancelled_ThrowsCancelledError()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 8, "Hatha", Space);
        slot.Cancel("ops.cancelled", DateTimeOffset.UtcNow);

        var ex = Assert.Throws<InvalidOperationException>(() => slot.OpenBooking());

        Assert.Equal("schedule.class_cancelled", ex.Message);
    }

    [Fact]
    public void OpenBooking_FromDraft_EmitsBookingOpened()
    {
        var tenantId = TenantId.New();
        var slot = ScheduleSlot.Create(tenantId, "Flow", ValidRange(), 8, "Hatha", Space);

        slot.OpenBooking();

        Assert.Equal(ScheduleSlotStatus.BookingOpen, slot.Status);
        var opened = Assert.Single(slot.DomainEvents.OfType<BookingOpened>());
        Assert.Equal(tenantId, opened.TenantId);
    }

    // #4599 — the state transition CreateSlotSeriesHandler uses for every occurrence of a multi-occurrence
    // series: the status still flips, but the individual announcement (BookingOpened) is withheld because
    // the caller will raise one SlotSeriesOpened for the whole group instead.
    [Fact]
    public void OpenBooking_Silent_FlipsStatus_ButEmitsNoBookingOpened()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 8, "Hatha", Space);

        slot.OpenBooking(silent: true);

        Assert.Equal(ScheduleSlotStatus.BookingOpen, slot.Status);
        Assert.Empty(slot.DomainEvents.OfType<BookingOpened>());
    }

    [Fact]
    public void RaiseSeriesOpened_OnStandaloneSlot_ThrowsNotInSeries()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 8, "Hatha", Space);

        var ex = Assert.Throws<InvalidOperationException>(() => slot.RaiseSeriesOpened(3));

        Assert.Equal("schedule.slot_not_in_series", ex.Message);
    }

    [Fact]
    public void RaiseSeriesOpened_WithFewerThanTwoOccurrences_ThrowsInvalidCount()
    {
        var groupId = Guid.NewGuid();
        var slot = ScheduleSlot.Create(
            TenantId.New(), "Flow", ValidRange(), 8, "Hatha", Space, recurrenceGroupId: groupId,
            eventType: ScheduleEventType.Series);

        var ex = Assert.Throws<InvalidOperationException>(() => slot.RaiseSeriesOpened(1));

        Assert.Equal("schedule.series_occurrence_count_invalid", ex.Message);
    }

    [Fact]
    public void RaiseSeriesOpened_OnSeriesSlot_EmitsSlotSeriesOpenedWithGroupAndCount()
    {
        var tenantId = TenantId.New();
        var groupId = Guid.NewGuid();
        var range = ValidRange();
        var slot = ScheduleSlot.Create(
            tenantId, "Flow", range, 8, "Hatha", Space, recurrenceGroupId: groupId,
            eventType: ScheduleEventType.Series);

        slot.RaiseSeriesOpened(4);

        var raised = Assert.Single(slot.DomainEvents.OfType<SlotSeriesOpened>());
        Assert.Equal(tenantId, raised.TenantId);
        Assert.Equal(groupId, raised.RecurrenceGroupId);
        Assert.Equal(slot.Id, raised.FirstSlotId);
        Assert.Equal("Flow", raised.Title);
        Assert.Equal(range.StartUtc, raised.FirstOccurrenceStartUtc);
        Assert.Equal(4, raised.OccurrenceCount);
    }

    [Fact]
    public void ClaimByPractitioner_WhenDraft_ThrowsNotOpenForClaim()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 8, "Hatha", Space);

        var ex = Assert.Throws<InvalidOperationException>(() => slot.ClaimByPractitioner(StudioInstructorId.New()));

        Assert.Equal("schedule.slot_not_open_for_claim", ex.Message);
    }

    [Fact]
    public void ClaimByPractitioner_WhenCancelled_ThrowsCancelledError()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 8, "Hatha", Space);
        slot.Cancel("ops.cancelled", DateTimeOffset.UtcNow);

        var ex = Assert.Throws<InvalidOperationException>(() => slot.ClaimByPractitioner(StudioInstructorId.New()));

        Assert.Equal("schedule.class_cancelled", ex.Message);
    }

    [Fact]
    public void ClaimByPractitioner_WhenAlreadyAssigned_ThrowsAlreadyClaimed()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 8, "Hatha", Space);
        slot.OpenBooking();
        slot.AssignInstructor(StudioInstructorId.New());

        var ex = Assert.Throws<InvalidOperationException>(() => slot.ClaimByPractitioner(StudioInstructorId.New()));

        Assert.Equal("schedule.slot_already_claimed", ex.Message);
    }

    [Fact]
    public void ClaimByPractitioner_WhenOpenAndUnassigned_AssignsAndEmitsSlotClaimedByPractitioner()
    {
        var tenantId = TenantId.New();
        var slot = ScheduleSlot.Create(tenantId, "Flow", ValidRange(), 8, "Hatha", Space);
        slot.OpenBooking();
        var instructorId = StudioInstructorId.New();

        slot.ClaimByPractitioner(instructorId);

        Assert.Equal(instructorId, slot.InstructorId);
        var claimed = Assert.Single(slot.DomainEvents.OfType<SlotClaimedByPractitioner>());
        Assert.Equal(tenantId, claimed.TenantId);
        Assert.Equal(instructorId, claimed.InstructorId);
    }

    // #2095 — the class cover image, mirroring Description's create-time contract: an optional trailing
    // param on Create, trimmed, null when blank.
    [Fact]
    public void Create_WithCoverImageUrl_SetsTrimmedCoverImageUrl()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 8, "Hatha", Space,
            coverImageUrl: "  /media/abc123  ");

        Assert.Equal("/media/abc123", slot.CoverImageUrl);
    }

    [Fact]
    public void Create_WithoutCoverImageUrl_LeavesCoverImageUrlNull()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 8, "Hatha", Space);

        Assert.Null(slot.CoverImageUrl);
    }

    [Fact]
    public void SetCoverImage_SetsTrimmedUrl()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 8, "Hatha", Space);

        slot.SetCoverImage("  /media/xyz789  ");

        Assert.Equal("/media/xyz789", slot.CoverImageUrl);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void SetCoverImage_BlankValue_ClearsToNull(string? coverImageUrl)
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 8, "Hatha", Space,
            coverImageUrl: "/media/original");

        slot.SetCoverImage(coverImageUrl);

        Assert.Null(slot.CoverImageUrl);
    }

    [Fact]
    public void SetCoverImage_WhenCancelled_ThrowsCancelledError()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 8, "Hatha", Space);
        slot.Cancel("ops.cancelled", DateTimeOffset.UtcNow);

        var ex = Assert.Throws<InvalidOperationException>(() => slot.SetCoverImage("/media/new"));

        Assert.Equal("schedule.class_cancelled", ex.Message);
    }

    // ── #3330 — EventType ──────────────────────────────────────────────────

    [Fact]
    public void Create_WithoutEventType_DefaultsToClass()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 8, "Hatha", Space);

        Assert.Equal(ScheduleEventType.Class, slot.EventType);
    }

    [Fact]
    public void Create_WithMasterclassEventType_PersistsIt()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 8, "Hatha", Space,
            eventType: ScheduleEventType.Masterclass);

        Assert.Equal(ScheduleEventType.Masterclass, slot.EventType);
    }

    // A single Create call cannot claim Series without also supplying the RecurrenceGroupId that makes
    // it one — the two facts are not independent (only CreateSlotSeriesHandler is meant to pair them).
    [Fact]
    public void Create_WithSeriesEventTypeButNoRecurrenceGroup_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 8, "Hatha", Space,
                eventType: ScheduleEventType.Series));

        Assert.Equal("schedule.event_type_series_requires_recurrence", ex.Message);
    }

    [Fact]
    public void Create_WithSeriesEventTypeAndRecurrenceGroup_Succeeds()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 8, "Hatha", Space,
            recurrenceGroupId: Guid.NewGuid(), eventType: ScheduleEventType.Series);

        Assert.Equal(ScheduleEventType.Series, slot.EventType);
    }

    [Fact]
    public void SetEventType_ClassToMasterclass_Succeeds()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 8, "Hatha", Space);

        slot.SetEventType(ScheduleEventType.Masterclass);

        Assert.Equal(ScheduleEventType.Masterclass, slot.EventType);
    }

    // The exact round trip the create form now relies on (#3330's DoD): a saved type is read back
    // unchanged, and a saved type can be RE-saved (an edit form resubmits every field, this one included).
    [Fact]
    public void SetEventType_ResavingTheSameValue_IsANoOp()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 8, "Hatha", Space,
            eventType: ScheduleEventType.Masterclass);

        slot.SetEventType(ScheduleEventType.Masterclass);

        Assert.Equal(ScheduleEventType.Masterclass, slot.EventType);
    }

    // Series is not a choice this method can grant: it requires N sibling slots sharing a
    // RecurrenceGroupId, which only CreateSlotSeriesHandler ever mints.
    [Fact]
    public void SetEventType_ToSeriesWithoutRecurrenceGroup_Throws()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 8, "Hatha", Space);

        var ex = Assert.Throws<InvalidOperationException>(() => slot.SetEventType(ScheduleEventType.Series));

        Assert.Equal("schedule.event_type_series_requires_recurrence", ex.Message);
    }

    // Nor can it be revoked: a slot already grouped into a recurrence cannot be relabelled away from
    // Series through this method — that would misdescribe a slot other occurrences still point at.
    [Fact]
    public void SetEventType_AbandoningSeriesWhileStillGrouped_Throws()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 8, "Hatha", Space,
            recurrenceGroupId: Guid.NewGuid(), eventType: ScheduleEventType.Series);

        var ex = Assert.Throws<InvalidOperationException>(() => slot.SetEventType(ScheduleEventType.Class));

        Assert.Equal("schedule.event_type_series_locked", ex.Message);
    }

    [Fact]
    public void SetEventType_WhenCancelled_ThrowsCancelledError()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 8, "Hatha", Space);
        slot.Cancel("ops.cancelled", DateTimeOffset.UtcNow);

        var ex = Assert.Throws<InvalidOperationException>(() => slot.SetEventType(ScheduleEventType.Masterclass));

        Assert.Equal("schedule.class_cancelled", ex.Message);
    }

    // #2805 — a slot is bookable only while it is open AND has not yet begun. ScheduleSlotStatus has no
    // terminal state, so a past class stays BookingOpen forever; the public/Telegram booking paths had no
    // time guard and accepted a booking for a class that had already started.
    private static ScheduleSlot OpenSlotWith(TimeRange range)
    {
        // CreateHistoricalFixture, not Create: this helper is also used with an already-started range
        // (IsBookableAt_OpenButAlreadyStarted_IsNotBookable), which Create refuses since #3351.
        var slot = ScheduleSlot.CreateHistoricalFixture(TenantId.New(), "Flow", range, 10, "Hatha", Space);
        slot.OpenBooking();
        return slot;
    }

    [Fact]
    public void IsBookableAt_OpenAndNotYetStarted_IsBookable()
    {
        var now = DateTimeOffset.UtcNow;
        var slot = OpenSlotWith(new TimeRange(now.AddHours(1), now.AddHours(2)));

        Assert.True(slot.IsBookableAt(now));
    }

    [Fact]
    public void IsBookableAt_OpenButAlreadyStarted_IsNotBookable()
    {
        var now = DateTimeOffset.UtcNow;
        var slot = OpenSlotWith(new TimeRange(now.AddHours(-1), now.AddHours(1)));

        Assert.False(slot.IsBookableAt(now));
    }

    // Exactly at «зараз» the class has begun — booking is closed.
    [Fact]
    public void IsBookableAt_StartingExactlyNow_IsNotBookable()
    {
        var now = DateTimeOffset.UtcNow;
        var slot = OpenSlotWith(new TimeRange(now, now.AddHours(1)));

        Assert.False(slot.IsBookableAt(now));
    }

    [Fact]
    public void IsBookableAt_DraftInFuture_IsNotBookable()
    {
        var now = DateTimeOffset.UtcNow;
        // Never opened → Draft: a future class not yet on sale is not bookable.
        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", new TimeRange(now.AddHours(1), now.AddHours(2)), 10, "Hatha", Space);

        Assert.False(slot.IsBookableAt(now));
    }

    [Fact]
    public void IsBookableAt_CancelledInFuture_IsNotBookable()
    {
        var now = DateTimeOffset.UtcNow;
        var slot = OpenSlotWith(new TimeRange(now.AddHours(1), now.AddHours(2)));
        slot.Cancel("ops.cancelled", DateTimeOffset.UtcNow);

        Assert.False(slot.IsBookableAt(now));
    }

    // TRC-ICAL-FEED-001 (#4403) — a class is public by default; the host opts individual sessions OUT
    // (e.g. a private workshop), not in.
    [Fact]
    public void Create_DefaultsIncludeInPublicFeedToTrue()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Morning Yoga", ValidRange(), 10, "Hatha", Space);

        Assert.True(slot.IncludeInPublicFeed);
    }

    [Fact]
    public void SetIncludeInPublicFeed_False_ExcludesFromFeed()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Private Workshop", ValidRange(), 10, "Hatha", Space);

        slot.SetIncludeInPublicFeed(false);

        Assert.False(slot.IncludeInPublicFeed);
    }

    [Fact]
    public void SetIncludeInPublicFeed_BackToTrue_ReincludesInFeed()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Morning Yoga", ValidRange(), 10, "Hatha", Space);
        slot.SetIncludeInPublicFeed(false);

        slot.SetIncludeInPublicFeed(true);

        Assert.True(slot.IncludeInPublicFeed);
    }

    // #4952/DEC-109 — a venue-less (street/outdoor/pop-up, DEC-107) slot: no tenant, no hall, owned by
    // the practitioner directly. TenantId and HallId both null and Owner.Kind is Practitioner.
    [Fact]
    public void Create_VenueLess_Succeeds()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());

        var slot = ScheduleSlot.Create(
            null, "Street Yoga", ValidRange(), 10, "Hatha", null,
            location: "Park", ownedBy: SlotOwner.Practitioner(actorId));

        Assert.Null(slot.TenantId);
        Assert.Null(slot.HallId);
        Assert.Equal(SlotOwnerKind.Practitioner, slot.Owner.Kind);
        Assert.Equal(actorId.Value, slot.Owner.Id);
    }

    // A hall is always a tenant's own row; naming one without the tenant that owns it is meaningless.
    [Fact]
    public void Create_WithHallButNoTenant_ThrowsHallRequiresTenant()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());

        var ex = Assert.Throws<InvalidOperationException>(() =>
            ScheduleSlot.Create(
                null, "Street Yoga", ValidRange(), 10, "Hatha", Space,
                ownedBy: SlotOwner.Practitioner(actorId)));

        Assert.Equal("schedule.hall_requires_tenant", ex.Message);
    }

    // A tenant with no hall is legal (a studio's own off-site event) — the invariant above is an
    // implication, not an equivalence.
    [Fact]
    public void Create_WithTenantButNoHall_Succeeds()
    {
        var tenantId = TenantId.New();

        var slot = ScheduleSlot.Create(tenantId, "Off-site Retreat", ValidRange(), 10, "Hatha", null);

        Assert.Equal(tenantId, slot.TenantId);
        Assert.Null(slot.HallId);
    }

    // #6523 — UpdateDetails used to refuse EVERY edit of a venue-less slot outright (`!TenantId.HasValue`),
    // not only a hall assignment: the owning practitioner could create the slot but never fix a typo in
    // its title. Narrowed to match Create's own guard shape (hallId.HasValue && !tenantId.HasValue) —
    // this test is the one Create_VenueLess_Succeeds's own comment promises for the edit side.
    [Fact]
    public void UpdateDetails_VenueLess_WithNoHall_Succeeds()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var slot = ScheduleSlot.Create(
            null, "Street Yoga", ValidRange(), 10, "Hatha", null,
            location: "Park", ownedBy: SlotOwner.Practitioner(actorId));

        slot.UpdateDetails("Street Yoga — Winter", "Hatha", hallId: null, capacity: 12, priceKopecks: 20000, hallCapacity: null);

        Assert.Equal("Street Yoga — Winter", slot.Title);
        Assert.Equal(12, slot.Capacity);
        Assert.Equal(20000, slot.PriceKopecks);
        Assert.Null(slot.HallId);
    }

    // A hall is still always a tenant's own row — the narrowed guard drops the blanket refusal, not the
    // invariant it was protecting. Editing a venue-less slot to NAME a hall stays refused.
    [Fact]
    public void UpdateDetails_VenueLess_WithHall_ThrowsHallRequiresTenant()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var slot = ScheduleSlot.Create(
            null, "Street Yoga", ValidRange(), 10, "Hatha", null,
            location: "Park", ownedBy: SlotOwner.Practitioner(actorId));

        var ex = Assert.Throws<InvalidOperationException>(() =>
            slot.UpdateDetails("Street Yoga", "Hatha", hallId: HallId.New(), capacity: 10, priceKopecks: null, hallCapacity: null));

        Assert.Equal("schedule.hall_requires_tenant", ex.Message);
    }

    // No tenant, no default owner: a caller who says nothing about ownership is refused rather than
    // silently defaulting to a studio that does not exist.
    [Fact]
    public void Create_WithNoTenantAndNoOwner_ThrowsSlotOwnerRequired()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            ScheduleSlot.Create(null, "Street Yoga", ValidRange(), 10, "Hatha", null));

        Assert.Equal("schedule.slot_owner_required", ex.Message);
    }

    // A Studio-kind owner is meaningless with no tenant to name as that studio.
    [Fact]
    public void Create_WithNoTenantAndStudioOwner_ThrowsVenuelessSlotRequiresPractitionerOwner()
    {
        var otherTenant = TenantId.New();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            ScheduleSlot.Create(
                null, "Street Yoga", ValidRange(), 10, "Hatha", null,
                ownedBy: SlotOwner.Studio(otherTenant)));

        Assert.Equal("schedule.venueless_slot_requires_practitioner_owner", ex.Message);
    }

    [Fact]
    public void SlotOwner_IsCoherentWith_NullTenant_TrueForPractitioner()
    {
        var owner = SlotOwner.Practitioner(new PlatformActorId(Guid.NewGuid()));

        Assert.True(owner.IsCoherentWith(null));
    }

    [Fact]
    public void SlotOwner_IsCoherentWith_NullTenant_FalseForStudio()
    {
        var owner = SlotOwner.Studio(TenantId.New());

        Assert.False(owner.IsCoherentWith(null));
    }

    // ── #6765 — Individual sessions and by-invitation slots (INV-SCH-006, INV-SCH-007) ──

    [Fact]
    public void Create_Individual_WithOneSeat_Succeeds()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "1:1", ValidRange(), 1, "Hatha", Space,
            eventType: ScheduleEventType.Individual);

        Assert.Equal(ScheduleEventType.Individual, slot.EventType);
        Assert.False(slot.ByInvitation);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(8)]
    public void Create_Individual_WithMoreThanOneSeat_Throws(int capacity)
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            ScheduleSlot.Create(TenantId.New(), "1:1", ValidRange(), capacity, "Hatha", Space,
                eventType: ScheduleEventType.Individual));

        Assert.Equal("schedule.individual_capacity_must_be_one", ex.Message);
    }

    [Fact]
    public void Create_Individual_InsideASeries_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            ScheduleSlot.Create(TenantId.New(), "1:1", ValidRange(), 1, "Hatha", Space,
                recurrenceGroupId: Guid.NewGuid(), eventType: ScheduleEventType.Individual));

        Assert.Equal("schedule.event_type_series_locked", ex.Message);
    }

    [Fact]
    public void UpdateDetails_OnIndividual_RefusesASecondSeat()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "1:1", ValidRange(), 1, "Hatha", Space,
            eventType: ScheduleEventType.Individual);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            slot.UpdateDetails("1:1", "Hatha", Space, 2, null, null));

        Assert.Equal("schedule.individual_capacity_must_be_one", ex.Message);
        Assert.Equal(1, slot.Capacity);
    }

    [Fact]
    public void SetEventType_ToIndividual_OnAGroupClass_Throws()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 8, "Hatha", Space);

        var ex = Assert.Throws<InvalidOperationException>(() => slot.SetEventType(ScheduleEventType.Individual));

        Assert.Equal("schedule.individual_capacity_must_be_one", ex.Message);
        Assert.Equal(ScheduleEventType.Class, slot.EventType);
    }

    [Fact]
    public void SetEventType_ToIndividual_OnAOneSeatClass_Succeeds()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 1, "Hatha", Space);

        slot.SetEventType(ScheduleEventType.Individual);

        Assert.Equal(ScheduleEventType.Individual, slot.EventType);
    }

    [Fact]
    public void Create_ByInvitation_OnIndividual_SetsTheFlag()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "1:1", ValidRange(), 1, "Hatha", Space,
            eventType: ScheduleEventType.Individual, byInvitation: true);

        Assert.True(slot.ByInvitation);
    }

    [Theory]
    [InlineData(ScheduleEventType.Class)]
    [InlineData(ScheduleEventType.Masterclass)]
    public void Create_ByInvitation_OnAGroupType_Throws(ScheduleEventType eventType)
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 1, "Hatha", Space,
                eventType: eventType, byInvitation: true));

        Assert.Equal("schedule.by_invitation_requires_individual", ex.Message);
    }

    [Fact]
    public void SetEventType_AwayFromIndividual_OnAByInvitationSlot_Throws()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "1:1", ValidRange(), 1, "Hatha", Space,
            eventType: ScheduleEventType.Individual, byInvitation: true);

        var ex = Assert.Throws<InvalidOperationException>(() => slot.SetEventType(ScheduleEventType.Class));

        Assert.Equal("schedule.by_invitation_requires_individual", ex.Message);
        Assert.Equal(ScheduleEventType.Individual, slot.EventType);
    }
}
