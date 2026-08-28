// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HostLeases;

namespace FlowOS.Modules.Leasing.Application.Commands;

// The STUDIO retracts its own offer before it is answered — tenant scope is the whole authorisation here,
// unlike Accept/Decline, because the studio is the party the row belongs to.
public sealed record WithdrawHostLeaseCommand(TenantId TenantId, HostLeaseId HostLeaseId);

public sealed class WithdrawHostLeaseHandler
{
    private readonly IHostLeaseRepository _leases;
    private readonly TimeProvider _clock;

    public WithdrawHostLeaseHandler(IHostLeaseRepository leases, TimeProvider clock)
    {
        _leases = leases;
        _clock = clock;
    }

    public async Task HandleAsync(WithdrawHostLeaseCommand command, CancellationToken cancellationToken)
    {
        var lease = await _leases.FindAsync(command.TenantId, command.HostLeaseId, cancellationToken)
            ?? throw new InvalidOperationException("host_lease.not_found");

        lease.Withdraw(_clock.GetUtcNow());
        await _leases.SaveChangesAsync(cancellationToken);
    }
}
