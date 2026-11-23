// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Relationships.Infrastructure.PlatformAdmin;

/// <summary>DEC-422, #11042. Either side is this person's own data — the person asked, or the one who pressed the button on the asker's side.</summary>
public sealed class ContactRequestEmptinessProbe : IEmptinessProbe
{
    private readonly RelationshipsDbContext _db;

    public ContactRequestEmptinessProbe(RelationshipsDbContext db) => _db = db;

    public string SourceName => "Relationships.ContactRequest";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.ContactRequests
            .AnyAsync(r => r.StudentId == actorId || r.RequestedBy == actorId, cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
