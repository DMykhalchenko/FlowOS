// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HostLeases;

namespace FlowOS.Modules.Leasing.Application.Commands;

// Ends a live grant early. It stops authorising the next create and touches nothing already created.
public sealed record EndHostLeaseCommand(TenantId TenantId, HostLeaseId HostLeaseId, string ReasonCode);

public sealed class EndHostLeaseHandler
{
    private readonly IHostLeaseRepository _leases;
    private readonly TimeProvider _clock;

    public EndHostLeaseHandler(IHostLeaseRepository leases, TimeProvider clock)
    {
        _leases = leases;
        _clock = clock;
    }

    public async Task HandleAsync(EndHostLeaseCommand command, CancellationToken cancellationToken)
    {
        var lease = await _leases.FindAsync(command.TenantId, command.HostLeaseId, cancellationToken)
            ?? throw new InvalidOperationException("host_lease.not_found");

        lease.End(command.ReasonCode, _clock.GetUtcNow());
        await _leases.SaveChangesAsync(cancellationToken);
    }
}
