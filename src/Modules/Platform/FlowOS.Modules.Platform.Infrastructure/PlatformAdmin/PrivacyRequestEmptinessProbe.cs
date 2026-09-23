// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Platform.Infrastructure.PlatformAdmin;

/// <summary>#6078. Any export/deletion request the actor themself raised (INV-PRIV-001) — the requester's own <c>ActorId</c>, never <c>ResolvedBy</c> (that field is the operator who fulfilled it, a string, not this actor).</summary>
public sealed class PrivacyRequestEmptinessProbe : IEmptinessProbe
{
    private readonly PlatformDbContext _db;

    public PrivacyRequestEmptinessProbe(PlatformDbContext db) => _db = db;

    public string SourceName => "Platform.PrivacyRequest";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.PrivacyRequests
            .AnyAsync(r => r.ActorId == actorId, cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
