// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using System.Text;
using FlowOS.Modules.Integrations.Domain.Zoom;

namespace FlowOS.Modules.Integrations.Application.Zoom;

// The parsed essentials of a meeting.participant_joined / meeting.participant_left delivery. The Web endpoint reads Zoom's JSON; names, e-mails and phone numbers in it are never carried this far.
public sealed record ReceiveZoomParticipantEventCommand(
    ZoomParticipantEventKind Kind,
    long MeetingId,
    string MeetingUuid,
    string ParticipantUuid,
    string? RegistrantId,
    DateTimeOffset OccurredAt,
    DateTimeOffset Now);

public enum ZoomParticipantEventOutcome
{
    Stored,
    // Zoom delivered it again: stored once already.
    Duplicate,
    // The meeting is not one FlowOS made (another app of the same Zoom account, a personal room): nothing is kept.
    UnknownMeeting,
}

public sealed class ReceiveZoomParticipantEventHandler
{
    private readonly IZoomMeetingRequestRepository _requests;
    private readonly IZoomParticipantEventRepository _events;

    public ReceiveZoomParticipantEventHandler(IZoomMeetingRequestRepository requests, IZoomParticipantEventRepository events)
    {
        _requests = requests;
        _events = events;
    }

    public async Task<ZoomParticipantEventOutcome> HandleAsync(ReceiveZoomParticipantEventCommand command, CancellationToken cancellationToken)
    {
        // The owner of the event is the host whose meeting it is — found through the request that made the meeting, which is the only record of «this meeting is ours».
        var request = await _requests.FindByMeetingIdAsync(command.MeetingId, cancellationToken).ConfigureAwait(false);
        if (request is null || request.Status != ZoomMeetingRequestStatus.Created)
            return ZoomParticipantEventOutcome.UnknownMeeting;

        var key = EventKeyOf(command);
        var stored = ZoomParticipantEvent.Record(
            request.ActorId, key, command.MeetingId, command.MeetingUuid, command.Kind, command.ParticipantUuid, command.RegistrantId, command.OccurredAt, command.Now);
        return await _events.TryAddAsync(stored, cancellationToken).ConfigureAwait(false)
            ? ZoomParticipantEventOutcome.Stored
            : ZoomParticipantEventOutcome.Duplicate;
    }

    // What makes one delivery «the same» as a repeat of it: what happened, in which meeting instance, to which participant, when. A participant who leaves and rejoins gets a different time, so is a different event.
    public static string EventKeyOf(ReceiveZoomParticipantEventCommand c)
    {
        var material = $"{c.Kind}|{c.MeetingUuid}|{c.ParticipantUuid}|{c.OccurredAt.UtcDateTime:O}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(material))).ToLowerInvariant();
    }
}
