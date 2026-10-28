using FlowOS.BuildingBlocks.Application.Places;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #7347 — entering and leaving an alarm through the handlers: the tenant scopes the lookup.
public sealed class SlotAlarmHandlerTests
{
    private static readonly DateTimeOffset Now = new(2099, 6, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Studio = TenantId.New();

    private static async Task<(FakeScheduleSlotRepository Repo, ScheduleSlot Slot)> OpenClassAsync()
    {
        var repo = new FakeScheduleSlotRepository();
        var slot = ScheduleSlot.Create(Studio, "Yoga", new TimeRange(Now.AddHours(1), Now.AddHours(2)), 8, "Hatha", HallId.New());
        slot.OpenBooking();
        await repo.AddAsync(slot, CancellationToken.None);
        return (repo, slot);
    }

    [Fact]
    public async Task EnterThenEnd_RoundTripsThroughTheDto()
    {
        var (repo, slot) = await OpenClassAsync();

        var held = await new EnterSlotAlarmHandler(repo).HandleAsync(new EnterSlotAlarmCommand(Studio, slot.Id), CancellationToken.None);
        Assert.Equal("Alarm", held.Status);

        var open = await new EndSlotAlarmHandler(repo).HandleAsync(new EndSlotAlarmCommand(Studio, slot.Id), CancellationToken.None);
        Assert.Equal("BookingOpen", open.Status);
    }

    [Fact]
    public async Task Enter_OtherTenantsSlot_IsNotFound_AndTheClassIsUntouched()
    {
        var (repo, slot) = await OpenClassAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new EnterSlotAlarmHandler(repo).HandleAsync(new EnterSlotAlarmCommand(TenantId.New(), slot.Id), CancellationToken.None));

        Assert.Equal("schedule.slot_not_found", ex.Message);
        Assert.Equal(ScheduleSlotStatus.BookingOpen, slot.Status);
    }

    [Fact]
    public async Task End_OtherTenantsSlot_IsNotFound_AndTheAlarmStays()
    {
        var (repo, slot) = await OpenClassAsync();
        await new EnterSlotAlarmHandler(repo).HandleAsync(new EnterSlotAlarmCommand(Studio, slot.Id), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new EndSlotAlarmHandler(repo).HandleAsync(new EndSlotAlarmCommand(TenantId.New(), slot.Id), CancellationToken.None));

        Assert.Equal("schedule.slot_not_found", ex.Message);
        Assert.Equal(ScheduleSlotStatus.Alarm, slot.Status);
    }

    private static async Task<(FakeScheduleSlotRepository Repo, ScheduleSlot Slot)> OpenStudioLessClassAsync()
    {
        var repo = new FakeScheduleSlotRepository();
        var slot = ScheduleSlot.Create(null, "Практика", new TimeRange(Now.AddHours(1), Now.AddHours(2)), 8, "Hatha", null, location: "Park", ownedBy: SlotOwner.Practitioner(PlatformActorId.New()));
        slot.OpenBooking();
        await repo.AddAsync(slot, CancellationToken.None);
        return (repo, slot);
    }

    [Fact]
    public async Task AClassWithNoStudio_EntersAndEndsAnAlarm_ByANullTenant()
    {
        var (repo, slot) = await OpenStudioLessClassAsync();

        var held = await new EnterSlotAlarmHandler(repo).HandleAsync(new EnterSlotAlarmCommand(null, slot.Id), CancellationToken.None);
        Assert.Equal("Alarm", held.Status);

        var open = await new EndSlotAlarmHandler(repo).HandleAsync(new EndSlotAlarmCommand(null, slot.Id), CancellationToken.None);
        Assert.Equal("BookingOpen", open.Status);
    }

    [Fact]
    public async Task ANullTenant_NeverReachesAStudiosClass()
    {
        var (repo, slot) = await OpenClassAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new EnterSlotAlarmHandler(repo).HandleAsync(new EnterSlotAlarmCommand(null, slot.Id), CancellationToken.None));

        Assert.Equal("schedule.slot_not_found", ex.Message);
        Assert.Equal(ScheduleSlotStatus.BookingOpen, slot.Status);
    }

    [Fact]
    public async Task AStudiosTenant_NeverReachesAClassWithNoStudio()
    {
        var (repo, slot) = await OpenStudioLessClassAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new EnterSlotAlarmHandler(repo).HandleAsync(new EnterSlotAlarmCommand(Studio, slot.Id), CancellationToken.None));

        Assert.Equal("schedule.slot_not_found", ex.Message);
        Assert.Equal(ScheduleSlotStatus.BookingOpen, slot.Status);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FixedRule(ShelterRule? studioRule) : IShelterRuleQuery
    {
        public Task<ShelterRule?> FindAsync(TenantId tenant, CancellationToken cancellationToken) => Task.FromResult(studioRule);

        public ShelterRule DefaultRule { get; } = new(ShelterRuleOutcome.PauseAndShelter, 45);
    }

    // The class began half an hour ago: a manual cancel refuses, which is why the alarm rule has its own way out.
    private static readonly DateTimeOffset Midway = Now.AddHours(1).AddMinutes(30);

    private static EnterSlotAlarmHandler HandlerFor(FakeScheduleSlotRepository repo, ShelterRule? rule)
        => new(repo, new FixedClock(Midway), new FixedRule(rule));

    [Fact]
    public async Task TheCancelRule_CancelsAClassThatHasAlreadyBegun_WhileAManualCancelStillRefuses()
    {
        var (repo, slot) = await OpenClassAsync();
        Assert.Equal("schedule.slot_already_started", Assert.Throws<InvalidOperationException>(() => slot.Cancel("manual", Midway)).Message);

        var result = await HandlerFor(repo, new ShelterRule(ShelterRuleOutcome.Cancel, null))
            .HandleAsync(new EnterSlotAlarmCommand(Studio, slot.Id), CancellationToken.None);

        Assert.Equal("Cancelled", result.Status);
        Assert.Contains(slot.DomainEvents, e => e is FlowOS.Modules.Scheduling.Domain.Events.ClassCancelled);
    }

    [Fact]
    public async Task TheContinueRule_LeavesTheClassAlone()
    {
        var (repo, slot) = await OpenClassAsync();

        var result = await HandlerFor(repo, new ShelterRule(ShelterRuleOutcome.ContinueOnSite, null))
            .HandleAsync(new EnterSlotAlarmCommand(Studio, slot.Id), CancellationToken.None);

        Assert.Equal("BookingOpen", result.Status);
        Assert.Null(slot.AlarmSinceUtc);
    }

    [Fact]
    public async Task ThePauseRule_AndAStudioThatDeclaredNone_BothHoldTheClass()
    {
        var (repo, slot) = await OpenClassAsync();
        Assert.Equal("Alarm", (await HandlerFor(repo, new ShelterRule(ShelterRuleOutcome.PauseAndShelter, 45))
            .HandleAsync(new EnterSlotAlarmCommand(Studio, slot.Id), CancellationToken.None)).Status);

        var (repo2, slot2) = await OpenClassAsync();
        Assert.Equal("Alarm", (await HandlerFor(repo2, null)
            .HandleAsync(new EnterSlotAlarmCommand(Studio, slot2.Id), CancellationToken.None)).Status);
    }

    [Fact]
    public async Task AClassWithNoStudio_RunsByTheDefaultRule_Pause()
    {
        var (repo, slot) = await OpenStudioLessClassAsync();

        var result = await HandlerFor(repo, new ShelterRule(ShelterRuleOutcome.Cancel, null))
            .HandleAsync(new EnterSlotAlarmCommand(null, slot.Id), CancellationToken.None);

        Assert.Equal("Alarm", result.Status);
    }

    [Fact]
    public async Task AnOnlineClass_IsNotTouchedByAnAlarm()
    {
        var repo = new FakeScheduleSlotRepository();
        var slot = ScheduleSlot.Create(Studio, "Online", new TimeRange(Now.AddHours(1), Now.AddHours(2)), 8, "Hatha", null,
            format: ClassFormat.Online, meetingLink: "https://meet.example.com/abc");
        slot.OpenBooking();
        await repo.AddAsync(slot, CancellationToken.None);

        var result = await HandlerFor(repo, new ShelterRule(ShelterRuleOutcome.Cancel, null))
            .HandleAsync(new EnterSlotAlarmCommand(Studio, slot.Id), CancellationToken.None);

        Assert.Equal("BookingOpen", result.Status);
    }

    [Fact]
    public void CancelFromAlarm_RefusesAClassThatIsNotInAlarm()
    {
        var slot = ScheduleSlot.Create(Studio, "Yoga", new TimeRange(Now.AddHours(1), Now.AddHours(2)), 8, "Hatha", HallId.New());
        slot.OpenBooking();

        Assert.Equal("schedule.slot_not_in_alarm", Assert.Throws<InvalidOperationException>(() => slot.CancelFromAlarm("alarm", Midway)).Message);
    }

    private static async Task<(FakeScheduleSlotRepository Repo, ScheduleSlot Slot)> MovedClassAsync()
    {
        var (repo, slot) = await OpenClassAsync();
        await HandlerFor(repo, new ShelterRule(ShelterRuleOutcome.PauseAndShelter, 45))
            .HandleAsync(new EnterSlotAlarmCommand(Studio, slot.Id), CancellationToken.None);
        await new MoveAlarmedSlotHandler(repo, new FixedClock(Midway.AddMinutes(50)))
            .HandleAsync(new MoveAlarmedSlotCommand(Studio, slot.Id), CancellationToken.None);
        return (repo, slot);
    }

    [Fact]
    public async Task AnAlarmedClass_IsMoved_KeepingItsTime_AsTheOriginalStart_AndEndingTheAlarm()
    {
        var (_, slot) = await MovedClassAsync();

        Assert.Equal(ScheduleSlotStatus.MovedPending, slot.Status);
        Assert.Null(slot.AlarmSinceUtc);
        Assert.Equal(Now.AddHours(1), slot.OriginalStart);
        Assert.Contains(slot.DomainEvents, e => e is FlowOS.Modules.Scheduling.Domain.Events.ClassAlarmEnded);
        Assert.Contains(slot.DomainEvents, e => e is FlowOS.Modules.Scheduling.Domain.Events.ClassMovedPending);
    }

    [Fact]
    public async Task OnlyAClassInAlarm_CanBeMoved()
    {
        var (repo, slot) = await OpenClassAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new MoveAlarmedSlotHandler(repo, new FixedClock(Midway)).HandleAsync(new MoveAlarmedSlotCommand(Studio, slot.Id), CancellationToken.None));

        Assert.Equal("schedule.slot_not_in_alarm", ex.Message);
    }

    [Fact]
    public async Task ChoosingANewTime_OpensTheClassForBookingAgain_AtTheSameLength()
    {
        var (repo, slot) = await MovedClassAsync();
        var later = Midway.AddDays(7);

        var result = await new ChooseNewTimeHandler(repo, new FixedClock(Midway.AddHours(1)))
            .HandleAsync(new ChooseNewTimeCommand(Studio, slot.Id, new TimeRange(later, later.AddHours(1))), CancellationToken.None);

        Assert.Equal("BookingOpen", result.Status);
        Assert.Equal(later, slot.TimeRange!.Value.StartUtc);
        Assert.Contains(slot.DomainEvents, e => e is FlowOS.Modules.Scheduling.Domain.Events.ScheduleUpdated);
    }

    [Fact]
    public async Task TheNewTime_MustBeAhead_AndKeepTheLength_AndTheClassMustBeMoved()
    {
        var (repo, slot) = await MovedClassAsync();
        var handler = new ChooseNewTimeHandler(repo, new FixedClock(Midway.AddHours(1)));
        var later = Midway.AddDays(7);

        Assert.Equal("schedule.new_time_in_past", (await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new ChooseNewTimeCommand(Studio, slot.Id, new TimeRange(Midway, Midway.AddHours(1))), CancellationToken.None))).Message);
        Assert.Equal("schedule.moved_class_length_changed", (await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new ChooseNewTimeCommand(Studio, slot.Id, new TimeRange(later, later.AddHours(2))), CancellationToken.None))).Message);

        var (repo2, open) = await OpenClassAsync();
        Assert.Equal("schedule.slot_not_moved_pending", (await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new ChooseNewTimeHandler(repo2, new FixedClock(Midway)).HandleAsync(new ChooseNewTimeCommand(Studio, open.Id, new TimeRange(later, later.AddHours(1))), CancellationToken.None))).Message);
    }

    [Fact]
    public async Task AMovedClass_CanStillBeCancelled_ByTheHost()
    {
        var (_, slot) = await MovedClassAsync();

        slot.Cancel("manual", Midway.AddHours(2));

        Assert.Equal(ScheduleSlotStatus.Cancelled, slot.Status);
    }

    // The host's choice of a time is held to the hall and the instructor, like any edit of a class's time; the form opens with «a week on, the same time» and says
    // whether that time is free.
    [Fact]
    public async Task TheSuggestion_IsAWeekOn_TheSameTime_TheSameLength_AndFreeWhenNothingTakesIt()
    {
        var (repo, slot) = await MovedClassAsync();

        var suggestion = await new SuggestNewTimeHandler(repo).HandleAsync(new SuggestNewTimeQuery(Studio, slot.Id, Midway), CancellationToken.None);

        Assert.Equal(Now.AddHours(1).AddDays(7), suggestion.StartUtc);
        Assert.Equal(Now.AddHours(2).AddDays(7), suggestion.EndUtc);
        Assert.True(suggestion.Free);
    }

    [Fact]
    public async Task TheSuggestion_IsNotFree_WhenTheHallIsTakenThen_AndChoosingThatTimeIsRefused()
    {
        var hall = HallId.New();
        var repo = new FakeScheduleSlotRepository();
        var moved = ScheduleSlot.Create(Studio, "Yoga", new TimeRange(Now.AddHours(1), Now.AddHours(2)), 8, "Hatha", hall);
        moved.OpenBooking();
        await repo.AddAsync(moved, CancellationToken.None);
        var other = ScheduleSlot.Create(Studio, "Pilates", new TimeRange(Now.AddHours(1).AddDays(7), Now.AddHours(2).AddDays(7)), 8, "Mat", hall);
        other.OpenBooking();
        await repo.AddAsync(other, CancellationToken.None);
        await HandlerFor(repo, new ShelterRule(ShelterRuleOutcome.PauseAndShelter, 45)).HandleAsync(new EnterSlotAlarmCommand(Studio, moved.Id), CancellationToken.None);
        await new MoveAlarmedSlotHandler(repo, new FixedClock(Midway.AddMinutes(50))).HandleAsync(new MoveAlarmedSlotCommand(Studio, moved.Id), CancellationToken.None);

        var suggestion = await new SuggestNewTimeHandler(repo).HandleAsync(new SuggestNewTimeQuery(Studio, moved.Id, Midway), CancellationToken.None);
        Assert.False(suggestion.Free);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new ChooseNewTimeHandler(repo, new FixedClock(Midway.AddHours(1)))
                .HandleAsync(new ChooseNewTimeCommand(Studio, moved.Id, new TimeRange(suggestion.StartUtc, suggestion.EndUtc)), CancellationToken.None));
        Assert.Equal("schedule.hall_unavailable", ex.Message);
        Assert.Equal(ScheduleSlotStatus.MovedPending, moved.Status);
    }

    [Fact]
    public async Task TheSuggestion_StepsOnAWeekAtATime_UntilItIsAhead()
    {
        var (repo, slot) = await MovedClassAsync();

        var suggestion = await new SuggestNewTimeHandler(repo).HandleAsync(new SuggestNewTimeQuery(Studio, slot.Id, Now.AddDays(20)), CancellationToken.None);

        Assert.Equal(Now.AddHours(1).AddDays(21), suggestion.StartUtc);
    }

    [Fact]
    public async Task OnlyAMovedClass_HasASuggestion()
    {
        var (repo, slot) = await OpenClassAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new SuggestNewTimeHandler(repo).HandleAsync(new SuggestNewTimeQuery(Studio, slot.Id, Midway), CancellationToken.None));

        Assert.Equal("schedule.slot_not_moved_pending", ex.Message);
    }
}
