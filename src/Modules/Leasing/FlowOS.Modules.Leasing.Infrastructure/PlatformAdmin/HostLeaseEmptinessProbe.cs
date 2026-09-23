// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Leasing.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Leasing.Infrastructure.PlatformAdmin;

/// <summary>#6064. Any <c>HostLease</c> granted to the actor (<c>GranteeActorId</c>).</summary>
public sealed class HostLeaseEmptinessProbe : IEmptinessProbe
{
    private readonly LeasingDbContext _db;

    public HostLeaseEmptinessProbe(LeasingDbContext db) => _db = db;

    public string SourceName => "Leasing.HostLease";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.HostLeases
            .AnyAsync(l => l.GranteeActorId == actorId, cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
