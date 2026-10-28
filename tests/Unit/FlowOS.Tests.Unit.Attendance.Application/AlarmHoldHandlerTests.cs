using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Attendance.Application;

// #7347 / DEC-229 item 6 — the timeout sweep leaves a class held by an alarm alone, and once the alarm ends it measures the grace from the end of the class
// PLUS the time it was held (owner 2026-10-28). The fake repository mirrors the real query exactly, so the real one is proved in the integration suite.
public sealed class AlarmHoldHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset End = new(2099, 6, 1, 12, 0, 0, TimeSpan.Zero);

    private static async Task<(FakeActOccurrenceRepository Repo, ActOccurrence Occurrence)> OpenAsync(TenantId? tenant = null)
    {
        var repo = new FakeActOccurrenceRepository();
        var occurrence = ActOccurrence.Open(tenant ?? Tenant, SlotId.New(), TrustSubjectRef.From(PlatformActorId.New()), End);
        await repo.AddAsync(occurrence, CancellationToken.None);
        return (repo, occurrence);
    }

    private static async Task<int> OverdueAtAsync(FakeActOccurrenceRepository repo, DateTimeOffset cutoff)
        => (await repo.FindOpenPastGraceAsync(cutoff, CancellationToken.None)).Count;

    [Fact]
    public async Task AClassOpenedDuringAnAlarm_IsHeldFromTheAlarmStart_ByTheManualOpen()
    {
        var repo = new FakeActOccurrenceRepository();
        var slot = SlotId.New();

        await new OpenActOccurrenceHandler(repo).HandleAsync(
            new OpenActOccurrenceCommand(Tenant, slot, TrustSubjectRef.From(PlatformActorId.New()), End, AlarmSinceUtc: End.AddMinutes(-10)), CancellationToken.None);

        Assert.Equal(0, await OverdueAtAsync(repo, End.AddDays(30)));
    }

    [Fact]
    public async Task AClassOpenedDuringAnAlarm_IsHeldFromTheAlarmStart_ByTheClockDrivenOpen()
    {
        var repo = new FakeActOccurrenceRepository();
        var slot = SlotId.New();

        await new OpenOccurrenceOnScheduleHandler(repo).HandleAsync(
            new OpenOccurrenceOnScheduleCommand(Tenant, slot, TrustSubjectRef.From(PlatformActorId.New()), End, AlarmSinceUtc: End.AddMinutes(-10)), CancellationToken.None);

        Assert.Equal(0, await OverdueAtAsync(repo, End.AddDays(30)));
    }

    [Fact]
    public async Task AHeldClass_IsNeverOverdue_HoweverLateTheCutoff()
    {
        var (repo, occurrence) = await OpenAsync();
        Assert.Equal(1, await OverdueAtAsync(repo, End.AddDays(30)));

        await new HoldOccurrenceForAlarmHandler(repo).HandleAsync(new HoldOccurrenceForAlarmCommand(Tenant, occurrence.SlotId, End), CancellationToken.None);

        Assert.Equal(0, await OverdueAtAsync(repo, End.AddDays(30)));
    }

    [Fact]
    public async Task AfterTheAlarmEnds_TheGraceStartsFromTheEndOfTheClassPlusTheTimeItWasHeld()
    {
        var (repo, occurrence) = await OpenAsync();
        await new HoldOccurrenceForAlarmHandler(repo).HandleAsync(new HoldOccurrenceForAlarmCommand(Tenant, occurrence.SlotId, End), CancellationToken.None);

        await new ReleaseOccurrenceFromAlarmHandler(repo).HandleAsync(new ReleaseOccurrenceFromAlarmCommand(Tenant, occurrence.SlotId, End.AddHours(2)), CancellationToken.None);

        Assert.Equal(0, await OverdueAtAsync(repo, End.AddHours(2).AddTicks(-1)));
        Assert.Equal(1, await OverdueAtAsync(repo, End.AddHours(2)));
    }

    [Fact]
    public async Task ARedeliveredEnd_DoesNotCountTheHeldTimeTwice()
    {
        var (repo, occurrence) = await OpenAsync();
        await new HoldOccurrenceForAlarmHandler(repo).HandleAsync(new HoldOccurrenceForAlarmCommand(Tenant, occurrence.SlotId, End), CancellationToken.None);
        var release = new ReleaseOccurrenceFromAlarmHandler(repo);
        var command = new ReleaseOccurrenceFromAlarmCommand(Tenant, occurrence.SlotId, End.AddHours(2));

        await release.HandleAsync(command, CancellationToken.None);
        await release.HandleAsync(command, CancellationToken.None);

        Assert.Equal(TimeSpan.FromHours(2), occurrence.AlarmHeldTotal);
    }

    [Fact]
    public async Task AClassThatNeverOpened_IsNotAnError_ForEitherSignal()
    {
        var repo = new FakeActOccurrenceRepository();

        await new HoldOccurrenceForAlarmHandler(repo).HandleAsync(new HoldOccurrenceForAlarmCommand(Tenant, SlotId.New(), End), CancellationToken.None);
        await new ReleaseOccurrenceFromAlarmHandler(repo).HandleAsync(new ReleaseOccurrenceFromAlarmCommand(Tenant, SlotId.New(), End), CancellationToken.None);
    }

    [Fact]
    public async Task AnAlarmOfOneTenant_DoesNotHoldAnotherTenantsClass()
    {
        var (repo, occurrence) = await OpenAsync();

        await new HoldOccurrenceForAlarmHandler(repo).HandleAsync(
            new HoldOccurrenceForAlarmCommand(TenantId.New(), occurrence.SlotId, End), CancellationToken.None);

        Assert.Null(occurrence.AlarmHeldSinceUtc);
        Assert.Equal(1, await OverdueAtAsync(repo, End.AddDays(30)));
    }

    [Fact]
    public async Task AMovedClass_ClosesItsOccurrenceAsMoved_AndTheNewTimeOpensANewOne()
    {
        var (repo, occurrence) = await OpenAsync();
        var moved = new MarkOccurrenceMovedHandler(repo);

        await moved.HandleAsync(new MarkOccurrenceMovedCommand(Tenant, occurrence.SlotId, occurrence.OpenedAt.AddHours(1)), CancellationToken.None);

        Assert.Equal(OccurrenceStatus.Moved, occurrence.Status);
        Assert.Null(await repo.FindBySlotAsync(occurrence.SlotId, Tenant, CancellationToken.None));

        await new OpenActOccurrenceHandler(repo).HandleAsync(
            new OpenActOccurrenceCommand(Tenant, occurrence.SlotId, TrustSubjectRef.From(PlatformActorId.New()), End.AddDays(7)), CancellationToken.None);
        Assert.NotNull(await repo.FindBySlotAsync(occurrence.SlotId, Tenant, CancellationToken.None));
    }

    [Fact]
    public async Task ARedeliveredMove_DoesNotCloseTheOccurrenceOfTheNewTime()
    {
        var (repo, old) = await OpenAsync();
        var movedAt = old.OpenedAt;
        var moved = new MarkOccurrenceMovedHandler(repo);
        await moved.HandleAsync(new MarkOccurrenceMovedCommand(Tenant, old.SlotId, movedAt), CancellationToken.None);
        await Task.Delay(5);
        await new OpenActOccurrenceHandler(repo).HandleAsync(
            new OpenActOccurrenceCommand(Tenant, old.SlotId, TrustSubjectRef.From(PlatformActorId.New()), End.AddDays(7)), CancellationToken.None);

        await moved.HandleAsync(new MarkOccurrenceMovedCommand(Tenant, old.SlotId, movedAt), CancellationToken.None);

        Assert.Equal(OccurrenceStatus.Open, (await repo.FindBySlotAsync(old.SlotId, Tenant, CancellationToken.None))!.Status);
    }

    [Fact]
    public async Task AMove_WithNoOccurrence_IsQuiet()
    {
        var repo = new FakeActOccurrenceRepository();

        await new MarkOccurrenceMovedHandler(repo).HandleAsync(new MarkOccurrenceMovedCommand(Tenant, SlotId.New(), End), CancellationToken.None);
    }
}
