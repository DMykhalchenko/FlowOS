// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Commands;

// SessionId is the Scheduling slot the practitioner saved from the prefilled create form. It is a bare Guid:
// the Web hand-off composes the two modules, Relationships never references Scheduling (#6794).
public sealed record LinkSessionInterestToSessionCommand(
    PlatformActorId PractitionerId, SessionInterestRequestId RequestId, Guid SessionId);

public sealed class LinkSessionInterestToSessionHandler
{
    private readonly ISessionInterestRequestRepository _requests;
    private readonly TimeProvider _clock;

    public LinkSessionInterestToSessionHandler(ISessionInterestRequestRepository requests, TimeProvider? clock = null)
    {
        _requests = requests;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task HandleAsync(LinkSessionInterestToSessionCommand command, CancellationToken cancellationToken)
    {
        var request = await _requests.FindAsync(command.RequestId, cancellationToken).ConfigureAwait(false);
        if (request is null || request.PractitionerId != command.PractitionerId)
            throw new InvalidOperationException(DomainErrorCodes.Relationships.InterestRequestNotFound);

        request.LinkSession(command.SessionId, _clock.GetUtcNow());
        await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
