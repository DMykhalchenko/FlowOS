// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HostLeases;

namespace FlowOS.Modules.Leasing.Application.Commands;

// Only the GRANTEE accepts (DEC-032/DEC-098), so the command carries the accepting actor and the handler
// refuses a lease offered to anyone else. Without that check the consent direction would be a comment:
// the row is tenant-owned by the STUDIO, so tenant scope alone cannot express "the other party agreed".
public sealed record AcceptHostLeaseCommand(TenantId TenantId, HostLeaseId HostLeaseId, PlatformActorId GranteeActorId);

public sealed class AcceptHostLeaseHandler
{
    private readonly IHostLeaseRepository _leases;
    private readonly TimeProvider _clock;

    public AcceptHostLeaseHandler(IHostLeaseRepository leases, TimeProvider clock)
    {
        _leases = leases;
        _clock = clock;
    }

    public async Task HandleAsync(AcceptHostLeaseCommand command, CancellationToken cancellationToken)
    {
        var lease = await _leases.FindAsync(command.TenantId, command.HostLeaseId, cancellationToken)
            ?? throw new InvalidOperationException("host_lease.not_found");

        if (lease.GranteeActorId != command.GranteeActorId)
            throw new InvalidOperationException("host_lease.not_the_grantee");

        lease.Accept(_clock.GetUtcNow());
        await _leases.SaveChangesAsync(cancellationToken);
    }
}
