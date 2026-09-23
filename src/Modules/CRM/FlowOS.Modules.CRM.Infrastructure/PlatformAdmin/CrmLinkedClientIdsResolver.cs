// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.CRM.Infrastructure.PlatformAdmin;

/// <summary>
/// #6064 — the CRM <c>linked_actor_id</c> resolution hop named in <see cref="ICrmLinkedClientIdsResolver"/>.
/// One person may be a client of several studios, so every matching <c>ClientId</c> is returned, not just
/// the first.
/// </summary>
public sealed class CrmLinkedClientIdsResolver : ICrmLinkedClientIdsResolver
{
    private readonly CrmDbContext _db;

    public CrmLinkedClientIdsResolver(CrmDbContext db) => _db = db;

    public async Task<IReadOnlyCollection<Guid>> ResolveAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => await _db.Clients
            .Where(c => c.LinkedActorId == actorId)
            .Select(c => c.Id.Value)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
}
