// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Integrations.Application.Zoom;

public sealed record EraseZoomDataCommand(PlatformActorId ActorId);

// GDPR erasure of a person (the AccountDeletion privacy request): their Zoom connection, and with it the tokens,
// and every meeting request recorded for them are deleted. The meetings themselves stay in the person's own Zoom
// account, which is theirs to clean; and the app stays authorised there until they remove it, which FlowOS can no
// longer act on because the tokens are gone. Idempotent: a redelivered outbox message finds nothing and ends.
public sealed class EraseZoomDataHandler
{
    private readonly IZoomConnectionRepository _connections;
    private readonly IZoomMeetingRequestRepository _requests;

    public EraseZoomDataHandler(IZoomConnectionRepository connections, IZoomMeetingRequestRepository requests)
    {
        _connections = connections;
        _requests = requests;
    }

    public async Task HandleAsync(EraseZoomDataCommand command, CancellationToken cancellationToken)
    {
        await _requests.RemoveAllByActorAsync(command.ActorId, cancellationToken).ConfigureAwait(false);
        await _connections.RemoveByActorAsync(command.ActorId, cancellationToken).ConfigureAwait(false);
        await _connections.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
