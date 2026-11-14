// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Integrations.Domain.Zoom;

// Z3 (#10375, DEC-411): one «participant joined» or «participant left» event of a meeting FlowOS made for a person, kept so that «Хто прийшов» can propose attendance from it. Platform-scoped like the
// request it hangs on: the owner is the HOST who made the meeting (found through ZoomMeetingRequest.MeetingId), never a tenant. Immutable — an event is a fact, recorded once.
//
// DATA MINIMISATION: no name, no e-mail, no phone. Zoom sends them with every event and none is kept; a participant is told apart by Zoom's per-meeting UUID and, when the meeting used
// registration, matched to a FlowOS person ONLY through the registrant id (Z2) — never by e-mail (zoom-integration.md §2).
public sealed class ZoomParticipantEvent : IPlatformOwned
{
    public ZoomParticipantEventId Id { get; private set; }
    public PlatformActorId ActorId { get; private set; }

    // A stable key of the event as Zoom sent it, so a delivery Zoom repeats is recognised and stored once.
    public string EventKey { get; private set; } = string.Empty;

    public long MeetingId { get; private set; }
    public string MeetingUuid { get; private set; } = string.Empty;
    public ZoomParticipantEventKind Kind { get; private set; }

    // Zoom's UUID of the participant for this meeting; pairs a join with its leave. Empty only if Zoom sent none.
    public string ParticipantUuid { get; private set; } = string.Empty;

    // Present when the participant came through registration (Z2); the only key to a FlowOS person.
    public string? RegistrantId { get; private set; }

    // join_time or leave_time, as Zoom states it.
    public DateTimeOffset OccurredAt { get; private set; }

    public DateTimeOffset ReceivedAt { get; private set; }

    // Required by EF Core for materialization.
    private ZoomParticipantEvent() { }

    private ZoomParticipantEvent(PlatformActorId actorId, string eventKey, long meetingId, string meetingUuid, ZoomParticipantEventKind kind, string participantUuid, string? registrantId, DateTimeOffset occurredAt, DateTimeOffset receivedAt)
    {
        Id = ZoomParticipantEventId.New();
        ActorId = actorId;
        EventKey = eventKey;
        MeetingId = meetingId;
        MeetingUuid = meetingUuid;
        Kind = kind;
        ParticipantUuid = participantUuid;
        RegistrantId = registrantId;
        OccurredAt = occurredAt;
        ReceivedAt = receivedAt;
    }

    public static ZoomParticipantEvent Record(
        PlatformActorId actorId, string eventKey, long meetingId, string meetingUuid, ZoomParticipantEventKind kind, string participantUuid, string? registrantId, DateTimeOffset occurredAt, DateTimeOffset receivedAt)
    {
        if (string.IsNullOrWhiteSpace(eventKey))
            throw new InvalidOperationException("zoom.participant_event.key_required");
        if (meetingId <= 0)
            throw new InvalidOperationException("zoom.participant_event.meeting_required");

        return new ZoomParticipantEvent(
            actorId, eventKey, meetingId, meetingUuid ?? string.Empty, kind, participantUuid ?? string.Empty,
            string.IsNullOrWhiteSpace(registrantId) ? null : registrantId, occurredAt, receivedAt);
    }
}
