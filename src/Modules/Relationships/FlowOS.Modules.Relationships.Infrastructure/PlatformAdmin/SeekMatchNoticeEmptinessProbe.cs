// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Relationships.Infrastructure.PlatformAdmin;

/// <summary>#12147. What a person was told about classes they looked for is their own data.</summary>
public sealed class SeekMatchNoticeEmptinessProbe : IEmptinessProbe
{
    private readonly RelationshipsDbContext _db;

    public SeekMatchNoticeEmptinessProbe(RelationshipsDbContext db) => _db = db;

    public string SourceName => "Relationships.SeekMatchNotice";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.SeekMatchNotices
            .AnyAsync(n => n.StudentId == actorId, cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
