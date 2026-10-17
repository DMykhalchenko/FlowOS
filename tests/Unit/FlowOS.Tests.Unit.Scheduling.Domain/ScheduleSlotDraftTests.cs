using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Domain;

// #7306 / DEC-204 item 7 — the event wizard's «Чернетка»: a slot born with owner and title only, whose full
// invariants are enforced when booking is opened. Times are anchored to the clock because Create (and OpenBooking
// for a draft) refuse a start in the past.
public sealed class ScheduleSlotDraftTests
{
    private static readonly HallId Space = HallId.New();

    private static TimeRange Range(int fromHours = 24) =>
        new(DateTimeOffset.UtcNow.AddHours(fromHours), DateTimeOffset.UtcNow.AddHours(fromHours + 1));

    private static ScheduleSlot MinimalDraft(TenantId? tenant = null) =>
        ScheduleSlot.CreateDraft(tenant ?? TenantId.New(), "Ранкова практика");

    [Fact]
    public void CreateDraft_NeedsOnlyAnOwnerAndATitle()
    {
        var tenant = TenantId.New();

        var slot = ScheduleSlot.CreateDraft(tenant, "  Ранкова практика  ");

        Assert.Equal("Ранкова практика", slot.Title);
        Assert.Equal(ScheduleSlotStatus.Draft, slot.Status);
        Assert.Equal(SlotOwner.Studio(tenant), slot.Owner);
        Assert.Null(slot.TimeRange);
        Assert.Null(slot.Capacity);
        Assert.Null(slot.Discipline);
        Assert.Null(slot.HallId);
        Assert.True(slot.CreationPending);
    }

    // A draft is nobody's class yet: ScheduleCreated carries a start and a capacity that do not exist, and its
    // consumers (calendar, rent charge, announcement) would act on an unpublished class.
    [Fact]
    public void CreateDraft_RaisesNoEvent()
    {
        Assert.Empty(MinimalDraft().DomainEvents);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void CreateDraft_RefusesABlankTitle(string title)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => ScheduleSlot.CreateDraft(TenantId.New(), title));
        Assert.Equal("schedule.slot_title_required", ex.Message);
    }

    [Fact]
    public void CreateDraft_RefusesATitleOver120()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => ScheduleSlot.CreateDraft(TenantId.New(), new string('x', 121)));
        Assert.Equal("schedule.slot_title_too_long", ex.Message);
    }

    // The ownership rules hold on a draft exactly as on Create (DEC-094 rule 1, DEC-109).
    [Fact]
    public void CreateDraft_VenuelessWithoutAnOwner_IsRefused()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => ScheduleSlot.CreateDraft(null, "Йога у парку"));
        Assert.Equal("schedule.slot_owner_required", ex.Message);
    }

    [Fact]
    public void CreateDraft_VenuelessWithAStudioOwner_IsRefused()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            ScheduleSlot.CreateDraft(null, "Йога у парку", SlotOwner.Studio(TenantId.New())));
        Assert.Equal("schedule.venueless_slot_requires_practitioner_owner", ex.Message);
    }

    [Fact]
    public void CreateDraft_VenuelessWithAPractitionerOwner_IsAccepted()
    {
        var slot = ScheduleSlot.CreateDraft(null, "Йога у парку", SlotOwner.Practitioner(PlatformActorId.New()));

        Assert.Null(slot.TenantId);
        Assert.Equal(SlotOwnerKind.Practitioner, slot.Owner.Kind);
    }

    [Fact]
    public void CreateDraft_OwnerOfAnotherTenant_IsRefused()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            ScheduleSlot.CreateDraft(TenantId.New(), "Практика", SlotOwner.Studio(TenantId.New())));
        Assert.Equal("schedule.slot_owner_tenant_mismatch", ex.Message);
    }

    [Fact]
    public void CreateDraft_AHallWithoutATenant_IsRefused()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            ScheduleSlot.CreateDraft(null, "Практика", SlotOwner.Practitioner(PlatformActorId.New()), hallId: Space));
        Assert.Equal("schedule.hall_requires_tenant", ex.Message);
    }

    // What IS given is checked by the rule Create applies to it.
    [Fact]
    public void CreateDraft_RefusesAGivenValueCreateWouldRefuse()
    {
        var tenant = TenantId.New();

        Assert.Equal("schedule.slot_invalid_time_range", Assert.Throws<InvalidOperationException>(() =>
            ScheduleSlot.CreateDraft(tenant, "P", timeRange: new TimeRange(Range().EndUtc, Range().StartUtc))).Message);
        Assert.Equal("schedule.capacity_invalid", Assert.Throws<InvalidOperationException>(() =>
            ScheduleSlot.CreateDraft(tenant, "P", capacity: 0)).Message);
        Assert.Equal("schedule.price_negative", Assert.Throws<InvalidOperationException>(() =>
            ScheduleSlot.CreateDraft(tenant, "P", priceKopecks: -1)).Message);
    }

    // The invariants of Create, at the transition, each with the key Create uses.
    [Fact]
    public void OpenBooking_OfADraftWithoutATime_IsRefused()
    {
        var slot = ScheduleSlot.CreateDraft(TenantId.New(), "P", capacity: 10, discipline: "Hatha", hallId: Space);

        var ex = Assert.Throws<InvalidOperationException>(() => slot.OpenBooking());

        Assert.Equal("schedule.slot_invalid_time_range", ex.Message);
        Assert.Equal(ScheduleSlotStatus.Draft, slot.Status);
    }

    [Fact]
    public void OpenBooking_OfADraftWithoutACapacity_IsRefused()
    {
        var slot = ScheduleSlot.CreateDraft(TenantId.New(), "P", timeRange: Range(), discipline: "Hatha", hallId: Space);

        Assert.Equal("schedule.capacity_invalid", Assert.Throws<InvalidOperationException>(() => slot.OpenBooking()).Message);
    }

    [Fact]
    public void OpenBooking_OfADraftWithoutADiscipline_IsRefused()
    {
        var slot = ScheduleSlot.CreateDraft(TenantId.New(), "P", timeRange: Range(), capacity: 10, hallId: Space);

        Assert.Equal("schedule.discipline_required", Assert.Throws<InvalidOperationException>(() => slot.OpenBooking()).Message);
    }

    [Fact]
    public void OpenBooking_OverTheHallCapacity_IsRefused()
    {
        var slot = ScheduleSlot.CreateDraft(
            TenantId.New(), "P", timeRange: Range(), capacity: 30, discipline: "Hatha", hallId: Space);

        var ex = Assert.Throws<InvalidOperationException>(() => slot.OpenBooking(hallCapacity: 20));

        Assert.Equal("schedule.slot_capacity_exceeds_hall", ex.Message);
    }

    // A time entered days ago may have passed by the time the draft is opened: a live create never mints a
    // past-started class, so neither does opening a draft.
    [Fact]
    public void OpenBooking_OfADraftWhoseStartHasPassed_IsRefused()
    {
        var slot = ScheduleSlot.CreateDraft(
            TenantId.New(), "P", timeRange: Range(24), capacity: 10, discipline: "Hatha", hallId: Space);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            slot.OpenBooking(nowUtc: DateTimeOffset.UtcNow.AddDays(3)));

        Assert.Equal("schedule.slot_start_in_past", ex.Message);
    }

    // The completed draft announces itself NOW, with its real facts: ScheduleCreated carries the time and the
    // capacity, BookingOpened follows. Before this point it raised nothing.
    [Fact]
    public void OpenBooking_OfACompleteDraft_RaisesScheduleCreatedWithTheRealFacts()
    {
        var tenant = TenantId.New();
        var range = Range();
        var slot = ScheduleSlot.CreateDraft(tenant, "P", timeRange: range, capacity: 12, discipline: "Hatha", hallId: Space);

        slot.OpenBooking(hallCapacity: 20, location: "Велика зала");

        Assert.Equal(ScheduleSlotStatus.BookingOpen, slot.Status);
        Assert.False(slot.CreationPending);
        var created = Assert.Single(slot.DomainEvents.OfType<ScheduleCreated>());
        Assert.Equal(range.StartUtc, created.StartUtc);
        Assert.Equal(range.EndUtc, created.EndUtc);
        Assert.Equal(12, created.Capacity);
        Assert.Equal("Велика зала", created.Location);
        Assert.Single(slot.DomainEvents.OfType<BookingOpened>());
    }

    // Opened twice (an idempotent retry of the command) must not announce the class twice.
    [Fact]
    public void OpeningADraftTwice_AnnouncesItOnce()
    {
        var slot = ScheduleSlot.CreateDraft(
            TenantId.New(), "P", timeRange: Range(), capacity: 12, discipline: "Hatha", hallId: Space);

        slot.OpenBooking();
        slot.OpenBooking();

        Assert.Single(slot.DomainEvents.OfType<ScheduleCreated>());
    }

    [Fact]
    public void UpdateDraftDetails_FillsTheDraftInWithoutRequiringAnythingElse()
    {
        var slot = MinimalDraft();

        slot.UpdateDraftDetails("Нова назва", discipline: null, hallId: null, capacity: 8, priceKopecks: 15_000);

        Assert.Equal("Нова назва", slot.Title);
        Assert.Equal(8, slot.Capacity);
        Assert.Equal(15_000, slot.PriceKopecks);
        Assert.Null(slot.Discipline);
        Assert.Empty(slot.DomainEvents);
    }

    [Fact]
    public void UpdateDraftDetails_OnASlotThatIsOpen_IsRefused()
    {
        var slot = ScheduleSlot.CreateDraft(
            TenantId.New(), "P", timeRange: Range(), capacity: 12, discipline: "Hatha", hallId: Space);
        slot.OpenBooking();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            slot.UpdateDraftDetails("P", null, null, null, null));

        Assert.Equal("schedule.slot_not_a_draft", ex.Message);
    }

    [Fact]
    public void UpdateTimeRange_OnATimelessDraft_SetsItWithoutRaisingScheduleUpdated()
    {
        var slot = MinimalDraft();

        slot.UpdateTimeRange(Range(), DateTimeOffset.UtcNow);

        Assert.NotNull(slot.TimeRange);
        Assert.Empty(slot.DomainEvents);
    }

    // Nobody heard of the draft, so there is nothing to retract: no ClassCancelled for the calendar and the rent
    // canceller to act on.
    [Fact]
    public void CancellingAnUnopenedDraft_RaisesNothing()
    {
        var slot = MinimalDraft();

        slot.Cancel("changed_my_mind", DateTimeOffset.UtcNow);

        Assert.Equal(ScheduleSlotStatus.Cancelled, slot.Status);
        Assert.Empty(slot.DomainEvents);
    }

    // Create-born slots are untouched by the new rules: they announce themselves at Create and are not pending.
    [Fact]
    public void ASlotFromCreate_IsNotPending_AndAnnouncesAtOnce()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "P", Range(), 10, "Hatha", Space);

        Assert.False(slot.CreationPending);
        Assert.Single(slot.DomainEvents.OfType<ScheduleCreated>());
    }

    [Fact]
    public void IsBookableAt_ATimelessDraft_IsFalse()
    {
        Assert.False(MinimalDraft().IsBookableAt(DateTimeOffset.UtcNow));
    }

    [Fact]
    public void ScheduledRange_OfATimelessDraft_ThrowsATypedKey()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => MinimalDraft().ScheduledRange);
        Assert.Equal("schedule.slot_has_no_time", ex.Message);
    }

    // #7860 — the format is fixed at creation, so an online wizard's draft is born online; the link may come later.
    [Fact]
    public void AnOnlineDraft_MayBeBornWithoutALink_ButNotWithAHall()
    {
        var slot = ScheduleSlot.CreateDraft(TenantId.New(), "P", format: ClassFormat.Online);
        Assert.Equal(ClassFormat.Online, slot.Format);
        Assert.Null(slot.MeetingLink);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            ScheduleSlot.CreateDraft(TenantId.New(), "P", hallId: Space, format: ClassFormat.Online));
        Assert.Equal("schedule.online_class_has_no_venue", ex.Message);
    }

    [Fact]
    public void AnInPersonDraft_CannotCarryAMeetingLink()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            ScheduleSlot.CreateDraft(TenantId.New(), "P", meetingLink: "https://meet.example.test/r"));
        Assert.Equal("schedule.meeting_link_requires_online", ex.Message);
    }

    [Fact]
    public void AnOnlineDraftWithoutALink_CannotBeOpened_AndOpensOnceItHasOne()
    {
        var slot = ScheduleSlot.CreateDraft(
            TenantId.New(), "P", timeRange: Range(), capacity: 10, discipline: "Hatha", format: ClassFormat.Online);

        Assert.Equal("schedule.online_link_required", Assert.Throws<InvalidOperationException>(() => slot.OpenBooking()).Message);

        slot.SetMeetingLink("https://meet.example.test/r", DateTimeOffset.UtcNow);
        slot.OpenBooking();

        Assert.Equal(ScheduleSlotStatus.BookingOpen, slot.Status);
    }

    [Fact]
    public void AssignSpace_GivesAnInPersonDraftItsPlace_AndLeavesAnExistingOneAlone()
    {
        var bare = ScheduleSlot.CreateDraft(TenantId.New(), "P");
        bare.AssignSpace(Space);
        Assert.Equal(Space, bare.HallId);

        var placed = ScheduleSlot.CreateDraft(TenantId.New(), "P", hallId: Space);
        placed.AssignSpace(HallId.New());
        Assert.Equal(Space, placed.HallId);
    }

    [Fact]
    public void AssignSpace_IsRefusedForAnOnlineDraft_ForAVenuelessOne_AndForASlotThatIsNotADraft()
    {
        var online = ScheduleSlot.CreateDraft(TenantId.New(), "P", format: ClassFormat.Online);
        Assert.Equal("schedule.online_class_has_no_venue", Assert.Throws<InvalidOperationException>(() => online.AssignSpace(Space)).Message);

        var venueless = ScheduleSlot.CreateDraft(null, "P", SlotOwner.Practitioner(PlatformActorId.New()));
        Assert.Equal("schedule.hall_requires_tenant", Assert.Throws<InvalidOperationException>(() => venueless.AssignSpace(Space)).Message);

        var whole = ScheduleSlot.Create(TenantId.New(), "P", Range(), 10, "Hatha", Space);
        Assert.Equal("schedule.slot_not_a_draft", Assert.Throws<InvalidOperationException>(() => whole.AssignSpace(Space)).Message);
    }
}
