using FlowOS.BuildingBlocks.Application.Places;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #7347 / DEC-385 item 6 — a class whose alarm outlasted the space's threshold is moved; only «Пауза й укриття» has a threshold.
public sealed class AlarmTransferSweeperTests
{
    private static readonly DateTimeOffset Now = new(2099, 6, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset AlarmAt = Now.AddHours(1).AddMinutes(30);
    private static readonly TenantId Studio = TenantId.New();

    private static ScheduleSlot AlarmedClass(TenantId? tenant)
    {
        var slot = ScheduleSlot.Create(
            tenant, "Yoga", new TimeRange(Now.AddHours(1), Now.AddHours(2)), 8, "Hatha", null,
            ownedBy: tenant is null ? SlotOwner.Practitioner(PlatformActorId.New()) : null, location: tenant is null ? "вул. Хрещатик 1" : null);
        slot.OpenBooking();
        slot.EnterAlarm(AlarmAt);
        return slot;
    }

    private static AlarmTransferSweeper SweeperFor(ScheduleSlot slot, ShelterRule? studioRule, bool enabled = true)
    {
        var reader = Substitute.For<IAlarmedSlotReader>();
        reader.GetInAlarmAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<ScheduleSlot>>([slot]));

        var repository = Substitute.For<IScheduleSlotRepository>();
        repository.FindAsync(slot.Id, Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(slot);
        repository.FindByIdAsync(slot.Id, Arg.Any<CancellationToken>()).Returns(slot);

        var rules = Substitute.For<IShelterRuleQuery>();
        rules.FindAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(studioRule);
        rules.DefaultRule.Returns(new ShelterRule(ShelterRuleOutcome.PauseAndShelter, 45));

        return new AlarmTransferSweeper(
            reader, rules, new MoveAlarmedSlotHandler(repository), Options.Create(new AlarmTransferOptions { Enabled = enabled }),
            NullLogger<AlarmTransferSweeper>.Instance);
    }

    [Fact]
    public async Task AClassPastItsStudiosThreshold_IsMoved()
    {
        var slot = AlarmedClass(Studio);

        var moved = await SweeperFor(slot, new ShelterRule(ShelterRuleOutcome.PauseAndShelter, 30)).SweepAsync(AlarmAt.AddMinutes(31), CancellationToken.None);

        Assert.Equal(1, moved);
        Assert.Equal(ScheduleSlotStatus.MovedPending, slot.Status);
    }

    [Fact]
    public async Task AClassBeforeItsThreshold_IsLeftInTheAlarm()
    {
        var slot = AlarmedClass(Studio);

        var moved = await SweeperFor(slot, new ShelterRule(ShelterRuleOutcome.PauseAndShelter, 30)).SweepAsync(AlarmAt.AddMinutes(29), CancellationToken.None);

        Assert.Equal(0, moved);
        Assert.Equal(ScheduleSlotStatus.Alarm, slot.Status);
    }

    [Fact]
    public async Task AStudioThatSetNoRule_RunsByTheDefault45Minutes()
    {
        var slot = AlarmedClass(Studio);
        var sweeper = SweeperFor(slot, null);

        Assert.Equal(0, await sweeper.SweepAsync(AlarmAt.AddMinutes(44), CancellationToken.None));
        Assert.Equal(1, await sweeper.SweepAsync(AlarmAt.AddMinutes(46), CancellationToken.None));
        Assert.Equal(ScheduleSlotStatus.MovedPending, slot.Status);
    }

    [Fact]
    public async Task ARuleOtherThanPause_HasNoThreshold()
    {
        var slot = AlarmedClass(Studio);

        Assert.Equal(0, await SweeperFor(slot, new ShelterRule(ShelterRuleOutcome.Cancel, null)).SweepAsync(AlarmAt.AddDays(3), CancellationToken.None));
    }

    [Fact]
    public async Task AClassWithNoStudio_RunsByTheDefault45Minutes()
    {
        var slot = AlarmedClass(null);
        var sweeper = SweeperFor(slot, null);

        Assert.Equal(0, await sweeper.SweepAsync(AlarmAt.AddMinutes(44), CancellationToken.None));
        Assert.Equal(1, await sweeper.SweepAsync(AlarmAt.AddMinutes(45), CancellationToken.None));
        Assert.Equal(ScheduleSlotStatus.MovedPending, slot.Status);
    }

    [Fact]
    public async Task WhenSwitchedOff_NothingIsMoved()
    {
        var slot = AlarmedClass(Studio);

        Assert.Equal(0, await SweeperFor(slot, new ShelterRule(ShelterRuleOutcome.PauseAndShelter, 30), enabled: false).SweepAsync(AlarmAt.AddDays(3), CancellationToken.None));
        Assert.Equal(ScheduleSlotStatus.Alarm, slot.Status);
    }
}
