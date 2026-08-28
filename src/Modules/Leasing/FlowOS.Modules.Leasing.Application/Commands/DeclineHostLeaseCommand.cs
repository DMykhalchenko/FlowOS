// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HostLeases;

namespace FlowOS.Modules.Leasing.Application.Commands;

// The grantee's other answer. Same actor check as Accept, for the same reason.
public sealed record DeclineHostLeaseCommand(TenantId TenantId, HostLeaseId HostLeaseId, PlatformActorId GranteeActorId);

public sealed class DeclineHostLeaseHandler
{
    private readonly IHostLeaseRepository _leases;
    private readonly TimeProvider _clock;

    public DeclineHostLeaseHandler(IHostLeaseRepository leases, TimeProvider clock)
    {
        _leases = leases;
        _clock = clock;
    }

    public async Task HandleAsync(DeclineHostLeaseCommand command, CancellationToken cancellationToken)
    {
        var lease = await _leases.FindAsync(command.TenantId, command.HostLeaseId, cancellationToken)
            ?? throw new InvalidOperationException("host_lease.not_found");

        if (lease.GranteeActorId != command.GranteeActorId)
            throw new InvalidOperationException("host_lease.not_the_grantee");

        lease.Decline(_clock.GetUtcNow());
        await _leases.SaveChangesAsync(cancellationToken);
    }
}
