// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Commands;

// «Подовжити на 30 днів» (MySeekRequestSheet, D52-X63a, #12147): the student who sent the request, and only they, gives it another 30 days.
public sealed record RenewSessionInterestCommand(PlatformActorId StudentId, SessionInterestRequestId RequestId);

public sealed class RenewSessionInterestHandler
{
    private readonly ISessionInterestRequestRepository _requests;
    private readonly TimeProvider _clock;

    public RenewSessionInterestHandler(ISessionInterestRequestRepository requests, TimeProvider? clock = null)
    {
        _requests = requests;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task HandleAsync(RenewSessionInterestCommand command, CancellationToken cancellationToken)
    {
        var request = await _requests.FindAsync(command.RequestId, cancellationToken).ConfigureAwait(false);
        if (request is null || request.StudentId != command.StudentId)
            throw new InvalidOperationException(DomainErrorCodes.Relationships.InterestRequestNotFound);

        request.Renew(_clock.GetUtcNow());
        await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
