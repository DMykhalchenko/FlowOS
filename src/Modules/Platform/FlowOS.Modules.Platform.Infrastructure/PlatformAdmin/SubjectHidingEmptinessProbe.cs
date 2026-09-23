// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Platform.Infrastructure.PlatformAdmin;

/// <summary>#6078. One row per person (DEC-139 §1), keyed by <c>ActorId</c> directly — any row at all means an operator has acted on this person's visibility.</summary>
public sealed class SubjectHidingEmptinessProbe : IEmptinessProbe
{
    private readonly PlatformDbContext _db;

    public SubjectHidingEmptinessProbe(PlatformDbContext db) => _db = db;

    public string SourceName => "Platform.SubjectHiding";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.SubjectHidings
            .AnyAsync(h => h.ActorId == actorId, cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
