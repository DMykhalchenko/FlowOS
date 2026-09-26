// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Commands;

public sealed record DeclineSessionInterestCommand(PlatformActorId PractitionerId, SessionInterestRequestId RequestId);

public sealed class DeclineSessionInterestHandler
{
    private readonly ISessionInterestRequestRepository _requests;
    private readonly TimeProvider _clock;

    public DeclineSessionInterestHandler(ISessionInterestRequestRepository requests, TimeProvider? clock = null)
    {
        _requests = requests;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task HandleAsync(DeclineSessionInterestCommand command, CancellationToken cancellationToken)
    {
        var request = await _requests.FindAsync(command.RequestId, cancellationToken).ConfigureAwait(false);
        if (request is null || request.PractitionerId != command.PractitionerId)
            throw new InvalidOperationException(DomainErrorCodes.Relationships.InterestRequestNotFound);

        request.Decline(_clock.GetUtcNow());
        await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
