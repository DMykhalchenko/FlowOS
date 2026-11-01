// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// DEC-255 D21-S4 — the asked teacher declines; the class stays with the host in «Потребує дії».
public sealed record DeclineSubstitutionCommand(TenantId TenantId, SubstitutionRequestId RequestId, PlatformActorId ActorId);

public sealed class DeclineSubstitutionHandler
{
    private readonly ISubstitutionRequestRepository _requests;
    private readonly TimeProvider _clock;

    public DeclineSubstitutionHandler(ISubstitutionRequestRepository requests, TimeProvider clock)
    {
        _requests = requests;
        _clock = clock;
    }

    public async Task HandleAsync(DeclineSubstitutionCommand command, CancellationToken cancellationToken)
    {
        var request = await _requests.FindAsync(command.TenantId, command.RequestId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("substitution.not_found");

        request.Decline(command.ActorId, _clock.GetUtcNow());

        await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
