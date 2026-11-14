// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Integrations.Domain.Zoom;

namespace FlowOS.Modules.Integrations.Application.Zoom;

// Removes the meeting a request made — because the class could not be created after it (DEC-410 item 1), or was cancelled.
public sealed record DeleteZoomMeetingCommand(PlatformActorId ActorId, Guid PendingSlotId, DateTimeOffset Now);

public sealed class DeleteZoomMeetingHandler
{
    private readonly IZoomApiClient _api;
    private readonly IZoomConnectionRepository _connections;
    private readonly IZoomMeetingRequestRepository _requests;
    private readonly ZoomAccessTokenProvider _tokens;

    public DeleteZoomMeetingHandler(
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

    // Idempotent: no request, or one that made nothing or is already deleted, is already in the state asked for.
    public async Task HandleAsync(DeleteZoomMeetingCommand command, CancellationToken cancellationToken)
    {
        var request = await _requests.FindAsync(command.ActorId, command.PendingSlotId, cancellationToken).ConfigureAwait(false);
        if (request is not { Status: ZoomMeetingRequestStatus.Created })
            return;

        var connection = await _connections.FindByActorAsync(command.ActorId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(ZoomErrors.NotConnected);
        var accessToken = await _tokens.GetAsync(connection, command.Now, cancellationToken).ConfigureAwait(false);

        try
        {
            await _api.DeleteMeetingAsync(accessToken, request.MeetingId!.Value, cancellationToken).ConfigureAwait(false);
        }
        catch (ZoomApiException ex) when (ex.Failure == ZoomApiFailure.Unauthorized)
        {
            await _tokens.RevokeAsync(connection, command.Now, cancellationToken).ConfigureAwait(false);
            throw new InvalidOperationException(ZoomErrors.ConnectionRevoked, ex);
        }
        catch (ZoomApiException ex)
        {
            // The row stays «Created»: the meeting may still exist, and a later delete can try again.
            throw new InvalidOperationException(ZoomErrors.MeetingRefused, ex);
        }

        request.MarkDeleted(command.Now);
        await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
