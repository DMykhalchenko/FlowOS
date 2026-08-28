// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HostLeases;

namespace FlowOS.Modules.Leasing.Application.Commands;

// HallId is a raw Guid because Leasing must not reference Scheduling's HallId — the caller resolves the
// hall and hands the value over opaquely. Null means every hall the studio holds.
public sealed record ProposeHostLeaseCommand(
    TenantId TenantId,
    PlatformActorId GranteeActorId,
    Guid? HallId,
    DateTimeOffset EffectiveFromUtc,
    DateTimeOffset EffectiveToUtc,
    long RateKopecks);

public sealed class ProposeHostLeaseHandler
{
    private readonly IHostLeaseRepository _leases;
    private readonly TimeProvider _clock;

    public ProposeHostLeaseHandler(IHostLeaseRepository leases, TimeProvider clock)
    {
        _leases = leases;
        _clock = clock;
    }

    public async Task<HostLease> HandleAsync(ProposeHostLeaseCommand command, CancellationToken cancellationToken)
    {
        var lease = HostLease.Propose(
            command.TenantId,
            command.GranteeActorId,
            command.HallId,
            command.EffectiveFromUtc,
            command.EffectiveToUtc,
            command.RateKopecks,
            _clock.GetUtcNow());

        await _leases.AddAsync(lease, cancellationToken);
        await _leases.SaveChangesAsync(cancellationToken);

        return lease;
    }
}
