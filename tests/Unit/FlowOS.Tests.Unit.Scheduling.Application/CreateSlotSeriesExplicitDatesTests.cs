// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// D52-G1 (#9684) — a series whose days are PICKED, not derived from a rule: the command takes the exact starts, one class per start. What a rule-made series guarantees
// (one RecurrenceGroupId, one announcement, the weekly online quota counted on every week) must hold for the picked list as well, and the list itself is checked.
public sealed class CreateSlotSeriesExplicitDatesTests
{
    private const string Room = "https://zoom.us/j/123456789?room=main";
    private static readonly PlatformActorId Teacher = PlatformActorId.New();
    private static readonly TenantId Studio = TenantId.New();

    // A Monday far enough ahead that every start below is in the future whatever day the suite runs.
    private static readonly DateTimeOffset Monday = NextMonday(DateTimeOffset.UtcNow.AddDays(30));

    private sealed class KyivZone : IScheduleTimeZone
    {
        public TimeZoneInfo Zone { get; } = TimeZoneInfo.FindSystemTimeZoneById("Europe/Kyiv");
    }

    private static DateTimeOffset NextMonday(DateTimeOffset from)
    {
        var d = from.UtcDateTime.Date;
        while (d.DayOfWeek != DayOfWeek.Monday) d = d.AddDays(1);
        return new DateTimeOffset(d.AddHours(10), TimeSpan.Zero);
    }

    private static CreateSlotSeriesHandler Handler(FakeScheduleSlotRepository repo, FakeProEntitlementQuery? quota = null) =>
        new(repo, new FakeHallRepository(), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository(), quota, new KyivZone());

    // A teacher's own in-person series: no studio, so no hall to seed — the address is the place.
    private static CreateSlotSeriesCommand InPerson(IReadOnlyList<DateTimeOffset> starts, RecurrenceFrequency frequency = RecurrenceFrequency.Weekly, int? occurrenceCount = null) =>
        new(null, "Особисті заняття", Monday, Monday.AddHours(1), 8, frequency, Discipline: "Hatha", OccurrenceCount: occurrenceCount,
            CreatedByActorId: Teacher, Location: "вул. Тестова, 1", ExplicitStartsUtc: starts);

    private static CreateSlotSeriesCommand Online(IReadOnlyList<DateTimeOffset> starts) =>
        new(Studio, "Yoga online", Monday, Monday.AddHours(1), 12, RecurrenceFrequency.Weekly, "Hatha",
            Format: ClassFormat.Online, MeetingLink: Room, ExplicitStartsUtc: starts);

    [Fact]
    public async Task EveryPickedDay_BecomesOneClass_AllSharingOneRecurrenceGroupId()
    {
        var repo = new FakeScheduleSlotRepository();
        // Picked out of order, and not a weekly rhythm: Monday, the Wednesday after, the Friday of the week after.
        var picked = new[] { Monday.AddDays(11), Monday, Monday.AddDays(2) };

        var created = await Handler(repo).HandleAsync(InPerson(picked), CancellationToken.None);

        Assert.Equal(3, created.Count);
        var slots = new List<ScheduleSlot>();
        foreach (var dto in created)
            slots.Add((await repo.FindByIdAsync(new ScheduleSlotId(dto.Id), CancellationToken.None))!);

        var groupId = Assert.Single(slots.Select(s => s.RecurrenceGroupId).Distinct());
        Assert.NotNull(groupId);
        Assert.NotEqual(Guid.Empty, groupId!.Value);
        Assert.Equal(picked.OrderBy(p => p), slots.Select(s => s.ScheduledRange.StartUtc).OrderBy(s => s));
        Assert.All(slots, s => Assert.Equal(TimeSpan.FromHours(1), s.ScheduledRange.EndUtc - s.ScheduledRange.StartUtc));
        Assert.All(slots, s => Assert.Equal(ScheduleEventType.Series, s.EventType));
    }

    [Fact]
    public async Task ThePickedSeries_AnnouncesItselfOnce_OnItsEarliestClass()
    {
        var repo = new FakeScheduleSlotRepository();
        var picked = new[] { Monday.AddDays(9), Monday.AddDays(2) };

        var created = await Handler(repo).HandleAsync(InPerson(picked), CancellationToken.None);

        var slots = new List<ScheduleSlot>();
        foreach (var dto in created)
            slots.Add((await repo.FindByIdAsync(new ScheduleSlotId(dto.Id), CancellationToken.None))!);
        var opened = Assert.Single(slots.SelectMany(s => s.DomainEvents).OfType<SlotSeriesOpened>());
        Assert.Equal(2, opened.OccurrenceCount);
        Assert.Equal(Monday.AddDays(2), opened.FirstOccurrenceStartUtc);
    }

    // The rule's fields describe a rule; with picked days there is none, so an invalid one is not an error.
    [Fact]
    public async Task WithPickedDays_TheRuleFieldsAreNotRead()
    {
        var repo = new FakeScheduleSlotRepository();

        var created = await Handler(repo).HandleAsync(InPerson([Monday, Monday.AddDays(3)], frequency: (RecurrenceFrequency)99, occurrenceCount: 0), CancellationToken.None);

        Assert.Equal(2, created.Count);
    }

    [Fact]
    public async Task NoPickedDay_IsRefused()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Handler(new FakeScheduleSlotRepository()).HandleAsync(InPerson([]), CancellationToken.None));

        Assert.Equal("schedule.recurrence_dates_required", ex.Message);
    }

    [Fact]
    public async Task TheSameDayPickedTwice_IsRefused_AndNothingIsWritten()
    {
        var repo = new FakeScheduleSlotRepository();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Handler(repo).HandleAsync(InPerson([Monday, Monday.AddDays(2), Monday]), CancellationToken.None));

        Assert.Equal("schedule.recurrence_dates_duplicate", ex.Message);
        Assert.Empty(await repo.GetOwnedOrLedInWindowAsync(Teacher, [], Monday.AddDays(-1), Monday.AddDays(400), CancellationToken.None));
    }

    [Fact]
    public async Task TwoStartsOnOneDay_AreTheSameDayTwice_AndRefused()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Handler(new FakeScheduleSlotRepository()).HandleAsync(InPerson([Monday, Monday.AddHours(1)]), CancellationToken.None));

        Assert.Equal("schedule.recurrence_dates_duplicate", ex.Message);
    }

    // The day is the studio's day: 22:30 UTC is already the next morning in Kyiv, so it shares a day with a Tuesday-morning start and not with Monday 10:00 UTC.
    [Fact]
    public async Task TheDayIsReadOnTheStudiosClock_NotInUtc()
    {
        var lateMonday = Monday.AddHours(12).AddMinutes(30);
        var tuesdayMorning = Monday.AddDays(1).AddHours(-2);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Handler(new FakeScheduleSlotRepository()).HandleAsync(InPerson([lateMonday, tuesdayMorning]), CancellationToken.None));
        Assert.Equal("schedule.recurrence_dates_duplicate", ex.Message);

        var created = await Handler(new FakeScheduleSlotRepository()).HandleAsync(InPerson([Monday, lateMonday]), CancellationToken.None);
        Assert.Equal(2, created.Count);
    }

    [Fact]
    public async Task MoreThanTheCapOfPickedDays_IsRefused()
    {
        var tooMany = Enumerable.Range(0, CreateSlotSeriesHandler.MaxOccurrences + 1).Select(i => Monday.AddDays(i)).ToList();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Handler(new FakeScheduleSlotRepository()).HandleAsync(InPerson(tooMany), CancellationToken.None));

        Assert.Equal("schedule.recurrence_count_exceeds_max", ex.Message);
    }

    [Fact]
    public async Task ThePickedCap_IsAccepted()
    {
        var atTheCap = Enumerable.Range(0, CreateSlotSeriesHandler.MaxOccurrences).Select(i => Monday.AddDays(i)).ToList();

        var created = await Handler(new FakeScheduleSlotRepository()).HandleAsync(InPerson(atTheCap), CancellationToken.None);

        Assert.Equal(CreateSlotSeriesHandler.MaxOccurrences, created.Count);
    }

    // D17-Q5 — a week is counted for every picked day, not only for the first one.
    [Fact]
    public async Task AnOnlineSeriesOfPickedDays_IsRefused_WhenAnyPickedWeekIsAlreadyFull_AndNothingIsWritten()
    {
        var repo = new FakeScheduleSlotRepository();
        var quota = new FakeProEntitlementQuery(freeOnlineClassesPerWeek: 1);
        var held = Monday.AddDays(7).AddHours(5);
        await new CreateScheduleSlotHandler(repo, new FakeHallRepository(), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository(), quota, new KyivZone())
            .HandleAsync(new CreateScheduleSlotCommand(Studio, "Yoga online", held, held.AddHours(1), 12, "Hatha", Format: ClassFormat.Online, MeetingLink: Room), CancellationToken.None);
        var before = await repo.CountOnlineByOwnerAsync(SlotOwner.Studio(Studio), Monday.AddDays(-1), Monday.AddDays(30), CancellationToken.None);

        // Weeks 1 and 3 are free, the picked Wednesday of week 2 lands in the week that is full.
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Handler(repo, quota).HandleAsync(Online([Monday, Monday.AddDays(9), Monday.AddDays(14)]), CancellationToken.None));

        Assert.Equal("platform.quota_exceeded.online_classes", ex.Message);
        Assert.Equal(before, await repo.CountOnlineByOwnerAsync(SlotOwner.Studio(Studio), Monday.AddDays(-1), Monday.AddDays(30), CancellationToken.None));
    }

    [Fact]
    public async Task TwoPickedDaysInOneWeek_AreTwoClassesOfThatWeek_AndExceedAnAllowanceOfOne()
    {
        var quota = new FakeProEntitlementQuery(freeOnlineClassesPerWeek: 1);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Handler(new FakeScheduleSlotRepository(), quota).HandleAsync(Online([Monday, Monday.AddDays(2)]), CancellationToken.None));

        Assert.Equal("platform.quota_exceeded.online_classes", ex.Message);
    }

    [Fact]
    public async Task AnOnlineSeriesOfPickedDays_OnePerWeek_IsCreated()
    {
        var repo = new FakeScheduleSlotRepository();
        var quota = new FakeProEntitlementQuery(freeOnlineClassesPerWeek: 1);

        var created = await Handler(repo, quota).HandleAsync(Online([Monday, Monday.AddDays(9), Monday.AddDays(14)]), CancellationToken.None);

        Assert.Equal(3, created.Count);
    }
}
