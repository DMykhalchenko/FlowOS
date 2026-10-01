// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Platform.Infrastructure.Identity;

// #6776 / TRC-COLLAB-RECOMMEND-001 — "is this person a Host of this studio", asked by Relationships to decide who
// may dismiss a recommendation addressed to a studio (owner, #6771: ANY host may, and it applies to the studio as a
// whole). Host is a role held by an account whose home tenant is the studio — the same reading
// PlatformAdminStudioRepository uses for a studio's owners — and a platform actor id is the account's own id.
// An account with no home tenant, or a different one, is not a host here, whatever role it holds.
internal sealed class StudioHostProbe : IStudioHostProbe
{
    private readonly PlatformDbContext _db;

    public StudioHostProbe(PlatformDbContext db) => _db = db;

    public async Task<bool> IsHostAsync(PlatformActorId actor, TenantId studio, CancellationToken cancellationToken)
        => await (
                from u in _db.Users.AsNoTracking()
                join ur in _db.UserRoles on u.Id equals ur.UserId
                join r in _db.Roles on ur.RoleId equals r.Id
                where u.Id == actor.Value && u.TenantId == studio && r.Name == FlowOSRoles.Host
                select u.Id)
            .AnyAsync(cancellationToken)
            .ConfigureAwait(false);
}
