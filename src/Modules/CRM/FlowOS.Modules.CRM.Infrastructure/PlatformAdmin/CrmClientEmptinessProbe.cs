// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.CRM.Infrastructure.PlatformAdmin;

/// <summary>
/// #5879 second slice. Any <c>Client</c> row linked to the actor (<c>linked_actor_id</c>) — this is also
/// the resolution hop the spec names for every client-scoped module (Attendance, Booking, Memberships,
/// Gamification, LearningPaths, Shop): a client-scoped probe needs the actor's client id(s) from here
/// first. This probe only asserts CRM's OWN data (a linked client row, including its GDPR consent
/// columns, which live on the same row); it does not reach into the client-scoped modules.
/// </summary>
public sealed class CrmClientEmptinessProbe : IEmptinessProbe
{
    private readonly CrmDbContext _db;

    public CrmClientEmptinessProbe(CrmDbContext db) => _db = db;

    public string SourceName => "CRM.Client";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.Clients
            .AnyAsync(c => c.LinkedActorId == actorId, cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
