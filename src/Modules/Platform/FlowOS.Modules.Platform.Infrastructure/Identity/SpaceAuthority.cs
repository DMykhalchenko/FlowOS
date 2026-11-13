// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Access;
using FlowOS.Modules.Platform.Domain.Access;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Platform.Infrastructure.Identity;

// DEC-257 / #7435 — the people of a space: the owner and the administrators. Two sources, in union, so nobody loses access:
//  - an ACTIVE SpaceMember row (an invited person holds nothing yet), and
//  - an account holding Host whose home tenant is the space — the reading D24-Q21 used before administrators existed, and still how a
//    space made by a seed or before the mapping is read. Removing an administrator revokes their Host and their tenant, so the second
//    source never resurrects them.
// A platform actor id is the account's own id.
internal sealed class SpaceAuthority : ISpaceAuthority, ISpaceOwnership
{
    private readonly PlatformDbContext _db;

    public SpaceAuthority(PlatformDbContext db) => _db = db;

    public async Task<bool> IsOwnerOrAdminAsync(PlatformActorId actor, TenantId space, CancellationToken cancellationToken)
    {
        var members = await ActiveMembersOf(space)
            .AnyAsync(m => m.ActorId == actor, cancellationToken)
            .ConfigureAwait(false);
        if (members)
            return true;

        return await HostsOf(space)
            .AnyAsync(id => id == actor.Value, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<PlatformActorId>> GetOwnersAndAdminsAsync(TenantId space, CancellationToken cancellationToken)
    {
        var members = await ActiveMembersOf(space)
            .Select(m => m.ActorId.Value)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var hosts = await HostsOf(space)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return [.. members.Union(hosts).Select(id => new PlatformActorId(id))];
    }

    public async Task<IReadOnlyList<TenantId>> GetSpacesOfAsync(PlatformActorId actor, CancellationToken cancellationToken)
    {
        var viaMember = await _db.SpaceMembers.AsNoTracking()
            .Where(m => m.ActorId == actor && m.Status == SpaceMemberStatus.Active)
            .Select(m => m.TenantId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var viaHost = await (from u in _db.Users.AsNoTracking()
                             join ur in _db.UserRoles on u.Id equals ur.UserId
                             join r in _db.Roles on ur.RoleId equals r.Id
                             where u.Id == actor.Value && u.TenantId != null && r.Name == FlowOSRoles.Host
                             select u.TenantId!.Value)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return [.. viaMember.Union(viaHost)];
    }

    public async Task<bool> IsOwnerAsync(PlatformActorId actor, TenantId space, CancellationToken cancellationToken)
    {
        var owner = await _db.SpaceMembers.AsNoTracking()
            .Where(m => m.TenantId == space && m.Role == SpaceRole.Owner)
            .Select(m => (PlatformActorId?)m.ActorId)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        if (owner is { } named)
            return named == actor;

        // No owner row: every Host of the space owns it — except one who is there AS an administrator. An accepted administrator holds the Host
        // role too, so without this exclusion a space the migration left ownerless would make its administrators owners.
        var isAdministrator = await _db.SpaceMembers.AsNoTracking()
            .AnyAsync(m => m.TenantId == space && m.ActorId == actor && m.Role == SpaceRole.Administrator, cancellationToken)
            .ConfigureAwait(false);

        return !isAdministrator
            && await HostsOf(space).AnyAsync(id => id == actor.Value, cancellationToken).ConfigureAwait(false);
    }

    private IQueryable<SpaceMember> ActiveMembersOf(TenantId space)
        => _db.SpaceMembers.AsNoTracking().Where(m => m.TenantId == space && m.Status == SpaceMemberStatus.Active);

    private IQueryable<Guid> HostsOf(TenantId space)
        => from u in _db.Users.AsNoTracking()
           join ur in _db.UserRoles on u.Id equals ur.UserId
           join r in _db.Roles on ur.RoleId equals r.Id
           where u.TenantId == space && r.Name == FlowOSRoles.Host
           select u.Id;
}
