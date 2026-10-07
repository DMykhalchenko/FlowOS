using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Booking;

namespace FlowOS.Tests.Component;

// #6978 / DEC-163 — the pure rule behind the guarded join-link read.
public sealed class OnlineJoinDecisionTests
{
    private const string Room = "https://zoom.us/j/123456789?room=main";
    private static readonly DateTimeOffset Start = DateTimeOffset.UtcNow.AddHours(5);

    private static ScheduleSlot Online() =>
        ScheduleSlot.Create(TenantId.New(), "Yoga online", new(Start, Start.AddHours(1)), 12, "Hatha", null,
            format: ClassFormat.Online, meetingLink: Room);

    [Fact]
    public void ConfirmedParticipant_InsideTheWindow_SeesTheLink()
    {
        var result = OnlineJoinDecision.Decide(Online(), viewerIsHost: false, viewerIsConfirmedParticipant: true, Start.AddMinutes(-10));

        Assert.Equal(OnlineJoinState.Revealed, result.State);
        Assert.Equal(Room, result.Link!.Value.Value);
        Assert.Null(result.OpensAtUtc);
    }

    [Fact]
    public void ConfirmedParticipant_BeforeTheWindow_IsToldWhenItOpens_AndGetsNoLink()
    {
        var result = OnlineJoinDecision.Decide(Online(), false, true, Start.AddHours(-2));

        Assert.Equal(OnlineJoinState.NotYetOpen, result.State);
        Assert.Null(result.Link);
        Assert.Equal(Start - ScheduleSlot.MeetingLinkUnlockLead, result.OpensAtUtc);
    }

    [Fact]
    public void ConfirmedParticipant_AfterTheWindow_GetsClosedAndNoLink()
    {
        var result = OnlineJoinDecision.Decide(Online(), false, true, Start.AddHours(1) + ScheduleSlot.MeetingLinkGrace);

        Assert.Equal(OnlineJoinState.Closed, result.State);
        Assert.Null(result.Link);
    }

    [Fact]
    public void Host_SeesTheLinkWithNoWindow()
    {
        var result = OnlineJoinDecision.Decide(Online(), viewerIsHost: true, viewerIsConfirmedParticipant: false, Start.AddDays(-3));

        Assert.Equal(OnlineJoinState.Revealed, result.State);
        Assert.NotNull(result.Link);
    }

    [Fact]
    public void Stranger_GetsTheSameAnswerAsANonexistentClass()
    {
        var result = OnlineJoinDecision.Decide(Online(), false, false, Start);

        Assert.Equal(OnlineJoinResult.NotAvailable, result);
    }

    [Fact]
    public void CancelledClass_RevealsNothing_EvenToTheHost()
    {
        var slot = Online();
        slot.Cancel("host_ill", DateTimeOffset.UtcNow);

        Assert.Equal(OnlineJoinState.Closed, OnlineJoinDecision.Decide(slot, true, false, Start).State);
        Assert.Null(OnlineJoinDecision.Decide(slot, false, true, Start).Link);
    }

    [Fact]
    public void InPersonClass_NeverHasALinkToReveal()
    {
        var inPerson = ScheduleSlot.Create(TenantId.New(), "Yoga", new(Start, Start.AddHours(1)), 12, "Hatha", HallId.New());

        Assert.Equal(OnlineJoinResult.NotAvailable, OnlineJoinDecision.Decide(inPerson, true, true, Start));
    }
}
