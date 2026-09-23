// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Scheduling.Infrastructure.PlatformAdmin;

/// <summary>#6078. Scheduling's own projection of a Leasing host grant (DEC-098) — <c>GranteeActorId</c> is the practitioner it was projected for, including a tombstoned (ended) grant.</summary>
public sealed class LeasedHostGrantEmptinessProbe : IEmptinessProbe
{
    private readonly SchedulingDbContext _db;

    public LeasedHostGrantEmptinessProbe(SchedulingDbContext db) => _db = db;

    public string SourceName => "Scheduling.LeasedHostGrant";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.LeasedHostGrants
            .AnyAsync(g => g.GranteeActorId == actorId, cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
