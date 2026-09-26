// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Commands;

public sealed record AcknowledgeSessionInterestCommand(PlatformActorId PractitionerId, SessionInterestRequestId RequestId);

public sealed class AcknowledgeSessionInterestHandler
{
    private readonly ISessionInterestRequestRepository _requests;
    private readonly TimeProvider _clock;

    public AcknowledgeSessionInterestHandler(ISessionInterestRequestRepository requests, TimeProvider? clock = null)
    {
        _requests = requests;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task HandleAsync(AcknowledgeSessionInterestCommand command, CancellationToken cancellationToken)
    {
        var request = await _requests.FindAsync(command.RequestId, cancellationToken).ConfigureAwait(false);
        if (request is null || request.PractitionerId != command.PractitionerId)
            throw new InvalidOperationException(DomainErrorCodes.Relationships.InterestRequestNotFound);

        request.Acknowledge(_clock.GetUtcNow());
        await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
