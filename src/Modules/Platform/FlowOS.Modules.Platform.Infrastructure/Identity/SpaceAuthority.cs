// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Platform.Infrastructure.Identity;

// D24-Q21 — the people of a space. A studio has one role today, Host, and no second person (DEC-257 item 3, #7435),
// so «owner and administrators» is read as «accounts holding Host whose home tenant is the space» — the same reading
// StudioHostProbe and PlatformAdminStudioRepository use. When #7435 adds administrators only this class changes.
// A platform actor id is the account's own id.
internal sealed class SpaceAuthority : ISpaceAuthority
{
    private readonly PlatformDbContext _db;

    public SpaceAuthority(PlatformDbContext db) => _db = db;

    public async Task<bool> IsOwnerOrAdminAsync(PlatformActorId actor, TenantId space, CancellationToken cancellationToken)
        => await HostsOf(space)
            .AnyAsync(id => id == actor.Value, cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<PlatformActorId>> GetOwnersAndAdminsAsync(TenantId space, CancellationToken cancellationToken)
    {
        var ids = await HostsOf(space)
            .Distinct()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return [.. ids.Select(id => new PlatformActorId(id))];
    }

    public async Task<IReadOnlyList<TenantId>> GetSpacesOfAsync(PlatformActorId actor, CancellationToken cancellationToken)
    {
        var spaces = await (from u in _db.Users.AsNoTracking()
                            join ur in _db.UserRoles on u.Id equals ur.UserId
                            join r in _db.Roles on ur.RoleId equals r.Id
                            where u.Id == actor.Value && u.TenantId != null && r.Name == FlowOSRoles.Host
                            select u.TenantId!.Value)
            .Distinct()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return [.. spaces];
    }

    private IQueryable<Guid> HostsOf(TenantId space)
        => from u in _db.Users.AsNoTracking()
           join ur in _db.UserRoles on u.Id equals ur.UserId
           join r in _db.Roles on ur.RoleId equals r.Id
           where u.TenantId == space && r.Name == FlowOSRoles.Host
           select u.Id;
}
