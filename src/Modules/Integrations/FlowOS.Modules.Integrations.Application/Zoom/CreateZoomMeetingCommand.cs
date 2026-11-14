// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Integrations.Domain.Zoom;

namespace FlowOS.Modules.Integrations.Application.Zoom;

// PendingSlotId is chosen by the create page BEFORE the class exists and is the same on every retry of one
// «Створити» — it is the idempotency key (DEC-410 item 2). ClassText is the class's own description; the token goes first.
public sealed record CreateZoomMeetingCommand(
    PlatformActorId ActorId,
    Guid PendingSlotId,
    string Topic,
    DateTimeOffset StartsAt,
    int DurationMinutes,
    string? ClassText,
    DateTimeOffset Now);

public sealed record CreateZoomMeetingResult(long MeetingId, string JoinUrl);

public sealed class CreateZoomMeetingHandler
{
    // A request still «Requested» this long after it was written is a process that died around the call, not one in flight.
    private static readonly TimeSpan InFlightWindow = TimeSpan.FromMinutes(2);

    private const int MaxAgendaLength = 2000;

    private readonly IZoomApiClient _api;
    private readonly IZoomConnectionRepository _connections;
    private readonly IZoomMeetingRequestRepository _requests;
    private readonly ZoomAccessTokenProvider _tokens;

    public CreateZoomMeetingHandler(
        IZoomApiClient api,
        IZoomConnectionRepository connections,
        IZoomMeetingRequestRepository requests,
        ZoomAccessTokenProvider tokens)
    {
        _api = api;
        _connections = connections;
        _requests = requests;
        _tokens = tokens;
    }

    public async Task<CreateZoomMeetingResult> HandleAsync(CreateZoomMeetingCommand command, CancellationToken cancellationToken)
    {
        var connection = await _connections.FindByActorAsync(command.ActorId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(ZoomErrors.NotConnected);

        var recover = false;
        var request = await _requests.FindAsync(command.ActorId, command.PendingSlotId, cancellationToken).ConfigureAwait(false);
        switch (request?.Status)
        {
            case ZoomMeetingRequestStatus.Created:
                return new CreateZoomMeetingResult(request.MeetingId!.Value, request.JoinUrl!);
            case ZoomMeetingRequestStatus.Deleted:
                throw new InvalidOperationException("zoom.request.already_resolved");
            case ZoomMeetingRequestStatus.Requested when command.Now - request.UpdatedAt < InFlightWindow:
                throw new InvalidOperationException(ZoomErrors.RequestInProgress);
            case ZoomMeetingRequestStatus.Requested or ZoomMeetingRequestStatus.Unknown:
                // Unknown, or Requested long enough ago that the process must have died around the call.
                recover = true;
                break;
        }

        // The token is taken BEFORE anything is written: an unreadable or revoked credential must not leave a request row behind that reads as «in flight» for two minutes.
        var accessToken = await _tokens.GetAsync(connection, command.Now, cancellationToken).ConfigureAwait(false);

        if (request is null)
        {
            // Written BEFORE the call to Zoom: whatever happens next, a retry finds this row (the unique key makes a racing second insert fail here, before it can reach Zoom).
            request = ZoomMeetingRequest.Begin(command.ActorId, command.PendingSlotId, command.Now);
            await _requests.AddAsync(request, cancellationToken).ConfigureAwait(false);
            await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        else if (request.Status == ZoomMeetingRequestStatus.Failed)
        {
            // Zoom said no: nothing exists on its side, so a new attempt needs no search.
            request.Retry(command.Now);
            await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        if (recover)
        {
            var adopted = await TryAdoptAsync(request, accessToken, command.Now, cancellationToken).ConfigureAwait(false);
            if (adopted is not null)
                return adopted;
        }

        return await CreateAsync(command, connection, request, accessToken, cancellationToken).ConfigureAwait(false);
    }

    // The outcome of an earlier call is not known: look for what it may have left on Zoom's side before creating again.
    private async Task<CreateZoomMeetingResult?> TryAdoptAsync(ZoomMeetingRequest request, string accessToken, DateTimeOffset now, CancellationToken cancellationToken)
    {
        IReadOnlyList<ZoomListedMeeting> upcoming;
        try
        {
            upcoming = await _api.ListUpcomingMeetingsAsync(accessToken, cancellationToken).ConfigureAwait(false);
        }
        catch (ZoomApiException ex)
        {
            // Not being able to look is not a licence to create a second one.
            throw new InvalidOperationException(ZoomErrors.OutcomeUnknown, ex);
        }

        var found = upcoming.FirstOrDefault(m => m.Agenda.StartsWith(request.AgendaToken, StringComparison.Ordinal));
        if (found is null)
            return null;

        request.MarkCreated(found.MeetingId, found.JoinUrl, now);
        await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new CreateZoomMeetingResult(found.MeetingId, found.JoinUrl);
    }

    private async Task<CreateZoomMeetingResult> CreateAsync(
        CreateZoomMeetingCommand command, ZoomConnection connection, ZoomMeetingRequest request, string accessToken, CancellationToken cancellationToken)
    {
        var agenda = string.IsNullOrWhiteSpace(command.ClassText)
            ? request.AgendaToken
            : $"{request.AgendaToken}\n{command.ClassText}";
        if (agenda.Length > MaxAgendaLength)
            agenda = agenda[..MaxAgendaLength];

        try
        {
            var meeting = await _api.CreateMeetingAsync(
                accessToken, new ZoomMeetingSpec(command.Topic, command.StartsAt, command.DurationMinutes, agenda), cancellationToken).ConfigureAwait(false);
            request.MarkCreated(meeting.MeetingId, meeting.JoinUrl, command.Now);
            await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return new CreateZoomMeetingResult(meeting.MeetingId, meeting.JoinUrl);
        }
        catch (ZoomApiException ex) when (ex.Failure == ZoomApiFailure.Unknown)
        {
            request.MarkUnknown(command.Now);
            await _requests.SaveChangesAsync(CancellationToken.None).ConfigureAwait(false);
            throw new InvalidOperationException(ZoomErrors.OutcomeUnknown, ex);
        }
        catch (ZoomApiException ex) when (ex.Failure == ZoomApiFailure.Unauthorized)
        {
            request.MarkFailed(ex.Code, command.Now);
            await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await _tokens.RevokeAsync(connection, command.Now, cancellationToken).ConfigureAwait(false);
            throw new InvalidOperationException(ZoomErrors.ConnectionRevoked, ex);
        }
        catch (ZoomApiException ex)
        {
            request.MarkFailed(ex.Code, command.Now);
            await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            throw new InvalidOperationException(ex.Failure == ZoomApiFailure.RateLimited ? ZoomErrors.RateLimited : ZoomErrors.MeetingRefused, ex);
        }
    }
}
