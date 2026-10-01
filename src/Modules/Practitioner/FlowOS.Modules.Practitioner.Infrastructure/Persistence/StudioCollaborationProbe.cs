// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence;

// #6776 / TRC-COLLAB-RECOMMEND-001 — the answer behind IStudioCollaborationProbe. The live set is the one
// InviteCollaborationHandler refuses a second invite on (Invited, Active, Paused); Declined, Withdrawn and Ended
// are "nothing in flight". Established wins over Invited when a pair somehow has both, because it is the more
// public of the two answers and the recommender is told only what the studio's roster already shows.
public sealed class StudioCollaborationProbe : IStudioCollaborationProbe
{
    private readonly PractitionerDbContext _db;

    public StudioCollaborationProbe(PractitionerDbContext db) => _db = db;

    public async Task<StudioCollaborationLiveness> GetLivenessAsync(
        TenantId studio, PlatformActorId practitioner, CancellationToken cancellationToken)
    {
        var statuses = await _db.StudioCollaborations.AsNoTracking()
            .Where(c => c.TenantId == studio && c.PractitionerActorId == practitioner)
            .Select(c => c.Status)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        if (statuses.Any(s => s is CollaborationStatus.Active or CollaborationStatus.Paused))
            return StudioCollaborationLiveness.Established;

        return statuses.Contains(CollaborationStatus.Invited)
            ? StudioCollaborationLiveness.Invited
            : StudioCollaborationLiveness.None;
    }
}
