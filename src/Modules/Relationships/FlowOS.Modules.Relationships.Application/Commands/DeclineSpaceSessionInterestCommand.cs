// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Commands;

public sealed record DeclineSpaceSessionInterestCommand(PlatformActorId ActorId, SessionInterestRequestId RequestId);

public sealed class DeclineSpaceSessionInterestHandler
{
    private readonly ISessionInterestRequestRepository _requests;
    private readonly ISpaceAuthority _spaces;
    private readonly TimeProvider _clock;

    public DeclineSpaceSessionInterestHandler(ISessionInterestRequestRepository requests, ISpaceAuthority spaces, TimeProvider? clock = null)
    {
        _requests = requests;
        _spaces = spaces;
        _clock = clock ?? TimeProvider.System;
    }

    // Anyone but an owner or administrator of the named space gets the refusal of a missing id, so a guessed id reveals nothing.
    public async Task HandleAsync(DeclineSpaceSessionInterestCommand command, CancellationToken cancellationToken)
    {
        var request = await _requests.FindAsync(command.RequestId, cancellationToken).ConfigureAwait(false);
        if (request is not { PractitionerId: null, StudioHintId: { } space }
            || !await _spaces.IsOwnerOrAdminAsync(command.ActorId, new TenantId(space), cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(DomainErrorCodes.Relationships.InterestRequestNotFound);

        request.DeclineBySpace(_clock.GetUtcNow());
        await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
