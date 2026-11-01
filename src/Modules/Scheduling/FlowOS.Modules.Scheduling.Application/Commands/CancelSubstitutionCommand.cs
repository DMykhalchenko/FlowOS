// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// The host withdraws a Pending request (to ask another teacher, DEC-255 D21-S4).
public sealed record CancelSubstitutionCommand(TenantId TenantId, SubstitutionRequestId RequestId, PlatformActorId ActorId);

public sealed class CancelSubstitutionHandler
{
    private readonly ISubstitutionRequestRepository _requests;
    private readonly TimeProvider _clock;

    public CancelSubstitutionHandler(ISubstitutionRequestRepository requests, TimeProvider clock)
    {
        _requests = requests;
        _clock = clock;
    }

    public async Task HandleAsync(CancelSubstitutionCommand command, CancellationToken cancellationToken)
    {
        var request = await _requests.FindAsync(command.TenantId, command.RequestId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("substitution.not_found");

        request.Cancel(command.ActorId, _clock.GetUtcNow());

        await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
