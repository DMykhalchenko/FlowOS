// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Integrations.Application.Zoom;
using FlowOS.Modules.Integrations.Domain.Zoom;
using Xunit;

namespace FlowOS.Tests.Unit.Integrations.Application.Zoom;

// Z3 (#10375, DEC-411) — what happens to a participant event Zoom delivers.
public sealed class ZoomParticipantEventHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 14, 18, 0, 0, TimeSpan.Zero);
    private const long MeetingId = 82825464015;

    private readonly FakeZoomMeetingRequestRepository _requests = new();
    private readonly FakeZoomParticipantEventRepository _events = new();
    private readonly PlatformActorId _host = PlatformActorId.New();

    private ReceiveZoomParticipantEventHandler Handler() => new(_requests, _events);

    private ZoomMeetingRequest MeetingOfTheHost(ZoomMeetingRequestStatus status = ZoomMeetingRequestStatus.Created)
    {
        var request = ZoomMeetingRequest.Begin(_host, Guid.NewGuid(), Now);
        if (status == ZoomMeetingRequestStatus.Created)
            request.MarkCreated(MeetingId, "https://example.com/j/82825464015", Now);
        else if (status == ZoomMeetingRequestStatus.Failed)
            request.MarkFailed("http_400", Now);
        _requests.Store.Add(request);
        return request;
    }

    private static ReceiveZoomParticipantEventCommand Event(
        ZoomParticipantEventKind kind = ZoomParticipantEventKind.Joined, long meetingId = MeetingId, string participant = "p-1", string? registrant = "r-1", int atMinute = 0)
        => new(kind, meetingId, "meeting-uuid-1", participant, registrant, Now.AddMinutes(atMinute), Now.AddMinutes(atMinute).AddSeconds(2));

    [Fact]
    public async Task AnEventOfAMeetingFlowOsMade_IsStoredUnderTheHostWhoMadeIt()
    {
        MeetingOfTheHost();

        var outcome = await Handler().HandleAsync(Event(), CancellationToken.None);

        Assert.Equal(ZoomParticipantEventOutcome.Stored, outcome);
        var stored = Assert.Single(_events.Store);
        Assert.Equal(_host, stored.ActorId);
        Assert.Equal(MeetingId, stored.MeetingId);
        Assert.Equal(ZoomParticipantEventKind.Joined, stored.Kind);
        Assert.Equal("p-1", stored.ParticipantUuid);
        Assert.Equal("r-1", stored.RegistrantId);
        Assert.Equal(Now, stored.OccurredAt);
    }

    [Fact]
    public async Task AMeetingFlowOsDidNotMake_KeepsNothing()
    {
        MeetingOfTheHost();

        var outcome = await Handler().HandleAsync(Event(meetingId: 999), CancellationToken.None);

        Assert.Equal(ZoomParticipantEventOutcome.UnknownMeeting, outcome);
        Assert.Empty(_events.Store);
    }

    [Theory]
    [InlineData(ZoomMeetingRequestStatus.Requested)]
    [InlineData(ZoomMeetingRequestStatus.Failed)]
    public async Task ARequestThatNeverMadeTheMeeting_KeepsNothing(ZoomMeetingRequestStatus status)
    {
        var request = MeetingOfTheHost(status);
        Assert.Null(request.MeetingId);

        var outcome = await Handler().HandleAsync(Event(), CancellationToken.None);

        Assert.Equal(ZoomParticipantEventOutcome.UnknownMeeting, outcome);
        Assert.Empty(_events.Store);
    }

    [Fact]
    public async Task ADeliveryZoomRepeats_IsStoredOnce()
    {
        MeetingOfTheHost();
        var handler = Handler();

        var first = await handler.HandleAsync(Event(), CancellationToken.None);
        var again = await handler.HandleAsync(Event(), CancellationToken.None);

        Assert.Equal(ZoomParticipantEventOutcome.Stored, first);
        Assert.Equal(ZoomParticipantEventOutcome.Duplicate, again);
        Assert.Single(_events.Store);
    }

    [Fact]
    public async Task AParticipantWhoLeavesAndRejoins_GivesDifferentEvents()
    {
        MeetingOfTheHost();
        var handler = Handler();

        await handler.HandleAsync(Event(ZoomParticipantEventKind.Joined, atMinute: 0), CancellationToken.None);
        await handler.HandleAsync(Event(ZoomParticipantEventKind.Left, atMinute: 20), CancellationToken.None);
        await handler.HandleAsync(Event(ZoomParticipantEventKind.Joined, atMinute: 25), CancellationToken.None);
        await handler.HandleAsync(Event(ZoomParticipantEventKind.Left, atMinute: 60), CancellationToken.None);

        Assert.Equal(4, _events.Store.Count);
        Assert.Equal(4, _events.Store.Select(e => e.EventKey).Distinct().Count());
    }

    [Fact]
    public void TheKeyTellsJoinFromLeave_ParticipantFromParticipant_AndOneMeetingInstanceFromAnother()
    {
        var baseline = ReceiveZoomParticipantEventHandler.EventKeyOf(Event());

        Assert.Equal(baseline, ReceiveZoomParticipantEventHandler.EventKeyOf(Event()));
        Assert.NotEqual(baseline, ReceiveZoomParticipantEventHandler.EventKeyOf(Event(ZoomParticipantEventKind.Left)));
        Assert.NotEqual(baseline, ReceiveZoomParticipantEventHandler.EventKeyOf(Event(participant: "p-2")));
        Assert.NotEqual(baseline, ReceiveZoomParticipantEventHandler.EventKeyOf(Event() with { MeetingUuid = "another-instance" }));
    }

    [Fact]
    public async Task AnEventWithNoRegistrant_IsStoredWithNone_NotWithAnEmailGuess()
    {
        MeetingOfTheHost();

        await Handler().HandleAsync(Event(registrant: null), CancellationToken.None);

        Assert.Null(Assert.Single(_events.Store).RegistrantId);
    }

    [Fact]
    public async Task OneHostsEvents_NeverReachAnotherHostsMeeting()
    {
        MeetingOfTheHost();
        var other = ZoomMeetingRequest.Begin(PlatformActorId.New(), Guid.NewGuid(), Now);
        other.MarkCreated(111, "https://example.com/j/111", Now);
        _requests.Store.Add(other);

        await Handler().HandleAsync(Event(), CancellationToken.None);
        await Handler().HandleAsync(Event(meetingId: 111, participant: "p-9"), CancellationToken.None);

        Assert.Equal(_host, _events.Store.Single(e => e.MeetingId == MeetingId).ActorId);
        Assert.Equal(other.ActorId, _events.Store.Single(e => e.MeetingId == 111).ActorId);
    }

    [Fact]
    public void TheStoredEvent_HasNoRoomForANameAnEmailOrAPhoneNumber()
    {
        var properties = typeof(ZoomParticipantEvent).GetProperties().Select(p => p.Name).ToArray();

        Assert.DoesNotContain(properties, n => n.Contains("Name", StringComparison.OrdinalIgnoreCase) && n != nameof(ZoomParticipantEvent.ParticipantUuid));
        Assert.DoesNotContain(properties, n => n.Contains("Email", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(properties, n => n.Contains("Phone", StringComparison.OrdinalIgnoreCase));
    }
}
