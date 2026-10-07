using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Domain;

public sealed class RecurringScheduleTests
{
    // #3058 — every materialisation now names the zone its wall-clock StartTime is meant in. Kyiv rather
    // than UTC on purpose: a UTC zone here would make these tests pass against the very relabelling the
    // change removes, and they would stop being evidence of anything.
    private static readonly TimeZoneInfo Kyiv = TimeZoneInfo.FindSystemTimeZoneById("Europe/Kyiv");

    private static readonly HallId Space = HallId.New();

    private static RecurringSchedule MondayYoga(TenantId tenantId) =>
        RecurringSchedule.Create(tenantId, "Monday Yoga", "Hatha", 10, null, DayOfWeek.Monday, TimeSpan.FromHours(9), TimeSpan.FromHours(1), Space);

    // #3058 — the defect this aggregate carried, and the one no other test here could see: `StartTime` is
    // a WALL CLOCK, and `new DateTimeOffset(current + StartTime, TimeSpan.Zero)` relabelled it as UTC
    // instead of converting it. Every occurrence of every series was three hours off in summer Kyiv, with
    // no admin involved — the failure was mass-produced by the template.
    //
    // The series below deliberately SPANS the DST boundary (Kyiv falls back on the last Sunday of
    // October), because that is what a constant offset cannot do: 09:00 must stay 09:00 for the person
    // walking in, which means the stored instant has to change by an hour across the change.
    [Fact]
    public void ASeriesSpanningDst_KeepsItsWallClock_SoTheStoredInstantShifts()
    {
        var schedule = MondayYoga(TenantId.New());

        var slots = schedule.MaterialiseSlots(
            new DateTimeOffset(2026, 10, 19, 0, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 11, 9, 0, 0, 0, TimeSpan.Zero),
            Kyiv);

        Assert.NotEmpty(slots);
        Assert.All(slots, s => Assert.Equal(9, TimeZoneInfo.ConvertTime(s.TimeRange.StartUtc, Kyiv).Hour));

        // And the instants really do differ either side of the change — if they did not, the wall clock
        // would only look preserved because nothing was converted at all.
        var hours = slots.Select(s => s.TimeRange.StartUtc.UtcDateTime.Hour).Distinct().ToList();
        Assert.Equal(2, hours.Count);
    }

    [Fact]
    public void AWallClockIsNotRelabelledAsUtc()
    {
        var schedule = MondayYoga(TenantId.New());

        var slots = schedule.MaterialiseSlots(
            new DateTimeOffset(2026, 7, 6, 0, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 7, 13, 0, 0, 0, TimeSpan.Zero),
            Kyiv);

        // Summer Kyiv is +3: 09:00 local is 06:00Z. The old code stored 09:00Z and called it done.
        Assert.All(slots, s => Assert.Equal(6, s.TimeRange.StartUtc.UtcDateTime.Hour));
    }

    // #2507 — the series is where the untagged slots came from: it carried NO discipline field at all,
    // so every occurrence it materialised was invisible to every student under the discovery filter
    // (#2500). A series must declare its practice, and each slot it mints inherits it.
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithoutDiscipline_ThrowsDisciplineRequired(string discipline)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => RecurringSchedule.Create(
            TenantId.New(), "Monday Yoga", discipline, 10, null, DayOfWeek.Monday, TimeSpan.FromHours(9), TimeSpan.FromHours(1), Space));

        Assert.Equal("schedule.discipline_required", ex.Message);
    }

    [Fact]
    public void MaterialisedSlots_InheritTheSeriesDiscipline()
    {
        var schedule = MondayYoga(TenantId.New());

        var slots = schedule.MaterialiseSlots(DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(14), Kyiv);

        Assert.NotEmpty(slots);
        Assert.All(slots, s => Assert.Equal("Hatha", s.Discipline));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithEmptyTitle_Throws(string title)
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            RecurringSchedule.Create(TenantId.New(), title, "Hatha", 10, null, DayOfWeek.Monday, TimeSpan.FromHours(9), TimeSpan.FromHours(1), Space));

        Assert.Equal("scheduling.recurring_title_required", ex.Message);
    }

    [Fact]
    public void Create_WithZeroCapacity_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            RecurringSchedule.Create(TenantId.New(), "Yoga", "Hatha", 0, null, DayOfWeek.Monday, TimeSpan.FromHours(9), TimeSpan.FromHours(1), Space));

        Assert.Equal("schedule.capacity_invalid", ex.Message);
    }

    [Fact]
    public void Create_WithZeroDuration_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            RecurringSchedule.Create(TenantId.New(), "Yoga", "Hatha", 10, null, DayOfWeek.Monday, TimeSpan.FromHours(9), TimeSpan.Zero, Space));

        Assert.Equal("scheduling.recurring_duration_invalid", ex.Message);
    }

    [Fact]
    public void MaterialiseSlots_ForOneWeek_ProducesOneMondaySlot()
    {
        var tenantId = TenantId.New();
        var schedule = MondayYoga(tenantId);

        // Monday 2026-06-15 through Sunday 2026-06-21
        var from = new DateTimeOffset(2026, 6, 15, 0, 0, 0, TimeSpan.Zero);
        var to = new DateTimeOffset(2026, 6, 21, 23, 59, 59, TimeSpan.Zero);

        var slots = schedule.MaterialiseSlots(from, to, Kyiv);

        Assert.Single(slots);
        var slot = slots[0];
        Assert.Equal(tenantId, slot.TenantId);
        Assert.Equal("Monday Yoga", slot.Title);
        Assert.Equal(10, slot.Capacity);
        Assert.Equal(schedule.Id.Value, slot.RecurrenceGroupId);
        // #3058 — these two lines used to expect 09:00Z / 10:00Z, and that is worth naming rather than
        // quietly editing: the test was ENCODING THE DEFECT. It asserted that a 09:00 wall-clock series
        // stores 09:00Z, which is true only if the wall clock is relabelled instead of converted. It went
        // green for as long as the bug existed and would have gone red the moment anyone fixed it.
        // 09:00 in Kyiv in June is 06:00Z, and the series still starts at 09:00 for the person walking in.
        Assert.Equal(new DateTimeOffset(2026, 6, 15, 6, 0, 0, TimeSpan.Zero), slot.TimeRange.StartUtc);
        Assert.Equal(new DateTimeOffset(2026, 6, 15, 7, 0, 0, TimeSpan.Zero), slot.TimeRange.EndUtc);
    }

    [Fact]
    public void MaterialiseSlots_ForTwoWeeks_ProducesTwoSlots()
    {
        var schedule = MondayYoga(TenantId.New());
        // Mon 2026-06-15 and Mon 2026-06-22
        var from = new DateTimeOffset(2026, 6, 15, 0, 0, 0, TimeSpan.Zero);
        var to = new DateTimeOffset(2026, 6, 28, 23, 59, 59, TimeSpan.Zero);

        var slots = schedule.MaterialiseSlots(from, to, Kyiv);

        Assert.Equal(2, slots.Count);
    }

    [Fact]
    public void MaterialiseSlots_WhenRangeHasNoMatchingDay_ReturnsEmpty()
    {
        var schedule = MondayYoga(TenantId.New());
        // Wednesday through Sunday — no Monday
        var from = new DateTimeOffset(2026, 6, 17, 0, 0, 0, TimeSpan.Zero);
        var to = new DateTimeOffset(2026, 6, 21, 23, 59, 59, TimeSpan.Zero);

        var slots = schedule.MaterialiseSlots(from, to, Kyiv);

        Assert.Empty(slots);
        Assert.Empty(schedule.DomainEvents.OfType<RecurringSlotsMaterialised>());
    }

    [Fact]
    public void MaterialiseSlots_WhenSlotsProduced_EmitsRecurringSlotsMaterialised()
    {
        var tenantId = TenantId.New();
        var schedule = MondayYoga(tenantId);
        // Monday 2026-06-15
        var from = new DateTimeOffset(2026, 6, 15, 0, 0, 0, TimeSpan.Zero);
        var to = new DateTimeOffset(2026, 6, 15, 23, 59, 59, TimeSpan.Zero);

        schedule.MaterialiseSlots(from, to, Kyiv);

        var evt = Assert.Single(schedule.DomainEvents.OfType<RecurringSlotsMaterialised>());
        Assert.Equal(tenantId, evt.TenantId);
        Assert.Equal(schedule.Id, evt.ScheduleId);
        Assert.Equal(1, evt.SlotCount);
    }

    [Fact]
    public void MaterialiseSlots_InvalidRange_Throws()
    {
        var schedule = MondayYoga(TenantId.New());
        var from = DateTimeOffset.UtcNow.AddDays(1);
        var to = DateTimeOffset.UtcNow;

        var ex = Assert.Throws<InvalidOperationException>(() =>
            schedule.MaterialiseSlots(from, to, Kyiv));

        Assert.Equal("scheduling.recurring_materialise_invalid_range", ex.Message);
    }

    [Fact]
    public void MaterialiseSlots_WithInstructor_SlotsCarryInstructorId()
    {
        var tenantId = TenantId.New();
        var instructorId = StudioInstructorId.New();
        var schedule = RecurringSchedule.Create(tenantId, "Pilates", "Hatha", 8, instructorId, DayOfWeek.Wednesday, TimeSpan.FromHours(10), TimeSpan.FromHours(1), Space);

        // Wednesday 2026-06-17
        var from = new DateTimeOffset(2026, 6, 17, 0, 0, 0, TimeSpan.Zero);
        var to = new DateTimeOffset(2026, 6, 17, 23, 59, 59, TimeSpan.Zero);

        var slots = schedule.MaterialiseSlots(from, to, Kyiv);

        Assert.Single(slots);
        Assert.Equal(instructorId, slots[0].InstructorId);
    }

    // #6978 / DEC-163 slice 5b — the shape of an online template, and what it hands each occurrence.
    private const string Room = "https://zoom.us/j/123456789?room=main";

    private static RecurringSchedule OnlineMondayYoga(TenantId tenantId) =>
        RecurringSchedule.Create(tenantId, "Online Yoga", "Hatha", 10, null, DayOfWeek.Monday, TimeSpan.FromHours(9),
            TimeSpan.FromHours(1), hallId: null, format: ClassFormat.Online, meetingLink: Room);

    [Fact]
    public void Create_Online_HoldsTheLinkAndNoHall()
    {
        var schedule = OnlineMondayYoga(TenantId.New());

        Assert.Equal(ClassFormat.Online, schedule.Format);
        Assert.Null(schedule.HallId);
        Assert.Equal(Room, schedule.MeetingLink!.Value.Value);
    }

    [Fact]
    public void Create_InPerson_HasNoLink()
    {
        var schedule = MondayYoga(TenantId.New());

        Assert.Equal(ClassFormat.InPerson, schedule.Format);
        Assert.Null(schedule.MeetingLink);
        Assert.Equal(Space, schedule.HallId);
    }

    [Fact]
    public void Create_Online_WithoutALink_IsRefused()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            RecurringSchedule.Create(TenantId.New(), "Online Yoga", "Hatha", 10, null, DayOfWeek.Monday,
                TimeSpan.FromHours(9), TimeSpan.FromHours(1), hallId: null, format: ClassFormat.Online));

        Assert.Equal("schedule.online_link_required", ex.Message);
    }

    [Fact]
    public void Create_Online_NamingAHall_IsRefused()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            RecurringSchedule.Create(TenantId.New(), "Online Yoga", "Hatha", 10, null, DayOfWeek.Monday,
                TimeSpan.FromHours(9), TimeSpan.FromHours(1), Space, format: ClassFormat.Online, meetingLink: Room));

        Assert.Equal("schedule.online_class_has_no_venue", ex.Message);
    }

    [Fact]
    public void Create_Online_WithAnInsecureLink_IsRefused()
    {
        Assert.Throws<InvalidOperationException>(() =>
            RecurringSchedule.Create(TenantId.New(), "Online Yoga", "Hatha", 10, null, DayOfWeek.Monday,
                TimeSpan.FromHours(9), TimeSpan.FromHours(1), hallId: null, format: ClassFormat.Online,
                meetingLink: "http://zoom.us/j/1"));
    }

    [Fact]
    public void Create_InPerson_WithALink_IsRefused()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            RecurringSchedule.Create(TenantId.New(), "Yoga", "Hatha", 10, null, DayOfWeek.Monday,
                TimeSpan.FromHours(9), TimeSpan.FromHours(1), Space, meetingLink: Room));

        Assert.Equal("schedule.meeting_link_requires_online", ex.Message);
    }

    [Fact]
    public void Create_InPerson_WithoutAHall_IsRefused()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            RecurringSchedule.Create(TenantId.New(), "Yoga", "Hatha", 10, null, DayOfWeek.Monday,
                TimeSpan.FromHours(9), TimeSpan.FromHours(1), hallId: null));

        Assert.Equal("scheduling.recurring_hall_required", ex.Message);
    }

    [Fact]
    public void MaterialiseSlots_Online_EveryOccurrenceIsOnlineWithTheOneLinkAndNoHall()
    {
        var slots = OnlineMondayYoga(TenantId.New())
            .MaterialiseSlots(new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2030, 1, 29, 0, 0, 0, TimeSpan.Zero), Kyiv);

        Assert.Equal(4, slots.Count);
        Assert.All(slots, s =>
        {
            Assert.Equal(ClassFormat.Online, s.Format);
            Assert.Equal(Room, s.MeetingLink!.Value.Value);
            Assert.Null(s.HallId);
        });
    }

    [Fact]
    public void MaterialiseSlots_Online_TheEventNeverCarriesTheLink()
    {
        var schedule = OnlineMondayYoga(TenantId.New());

        schedule.MaterialiseSlots(new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2030, 1, 29, 0, 0, 0, TimeSpan.Zero), Kyiv);

        var raised = Assert.Single(schedule.DomainEvents);
        Assert.DoesNotContain(Room, raised.ToString());
    }
}
