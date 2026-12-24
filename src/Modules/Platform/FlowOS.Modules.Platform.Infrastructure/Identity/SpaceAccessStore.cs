// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Access;
using FlowOS.Modules.Platform.Domain.Access;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Platform.Infrastructure.Identity;

// DEC-257 / #7435. The role, the home tenant and the SpaceMember row change in the SAME SaveChanges, so an administrator is never half-made.
// The security stamp is rotated on both grant and revoke: the Host role and the tenant travel as claims in the cookie, and without a new stamp
// a removed administrator would keep acting as one until the cookie expired.
internal sealed class SpaceAccessStore : ISpaceAccessStore
{
    private readonly PlatformDbContext _db;

    public SpaceAccessStore(PlatformDbContext db) => _db = db;

    public async Task<PlatformActorId?> FindActorByEmailAsync(string email, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(email))
            return null;

        var normalized = email.Trim().ToUpperInvariant();
        var id = await _db.Users.AsNoTracking()
            .Where(u => u.NormalizedEmail == normalized)
            .Select(u => (Guid?)u.Id)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        return id is { } found ? new PlatformActorId(found) : null;
    }

    public Task<SpaceMember?> FindMemberAsync(TenantId space, PlatformActorId actor, CancellationToken cancellationToken)
        => _db.SpaceMembers.FirstOrDefaultAsync(m => m.TenantId == space && m.ActorId == actor, cancellationToken);

    public Task<bool> HasOtherSpaceAsync(PlatformActorId actor, TenantId space, CancellationToken cancellationToken)
        => _db.Users.AsNoTracking()
            .AnyAsync(u => u.Id == actor.Value && u.TenantId != null && u.TenantId != space, cancellationToken);

    public async Task<IReadOnlyList<SpaceMember>> ListMembersAsync(TenantId space, CancellationToken cancellationToken)
        => await _db.SpaceMembers.AsNoTracking()
            .Where(m => m.TenantId == space)
            .OrderBy(m => m.CreatedAtUtc).ThenBy(m => m.Id) // #11449
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public void Add(SpaceMember member) => _db.SpaceMembers.Add(member);

    public void Remove(SpaceMember member) => _db.SpaceMembers.Remove(member);

    public async Task GrantStaffAccessAsync(PlatformActorId actor, TenantId space, CancellationToken cancellationToken)
    {
        var user = await _db.Users.FirstAsync(u => u.Id == actor.Value, cancellationToken).ConfigureAwait(false);
        if (user.TenantId is null)
            user.AssignTenant(space);

        var host = await HostRoleAsync(cancellationToken).ConfigureAwait(false);
        var holds = await _db.UserRoles.AnyAsync(ur => ur.UserId == user.Id && ur.RoleId == host.Id, cancellationToken).ConfigureAwait(false);
        if (!holds)
            _db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = user.Id, RoleId = host.Id });

        user.SecurityStamp = Guid.NewGuid().ToString("D");
    }

    public async Task RevokeStaffAccessAsync(PlatformActorId actor, TenantId space, CancellationToken cancellationToken)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == actor.Value, cancellationToken).ConfigureAwait(false);
        if (user is null)
            return;

        if (user.TenantId == space)
            user.ReleaseTenant(space);

        var host = await HostRoleAsync(cancellationToken).ConfigureAwait(false);
        var role = await _db.UserRoles.FirstOrDefaultAsync(ur => ur.UserId == user.Id && ur.RoleId == host.Id, cancellationToken).ConfigureAwait(false);
        if (role is not null)
            _db.UserRoles.Remove(role);

        user.SecurityStamp = Guid.NewGuid().ToString("D");
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => _db.SaveChangesAsync(cancellationToken);

    public Task InTransactionAsync(Func<Task> saves, CancellationToken cancellationToken)
        => _db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            await saves().ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        });

    private async Task<FlowOSRole> HostRoleAsync(CancellationToken cancellationToken)
    {
        var role = await _db.Roles.FirstOrDefaultAsync(r => r.Name == FlowOSRoles.Host, cancellationToken).ConfigureAwait(false);
        if (role is not null)
            return role;

        // Added, not saved: the role and the access it gives commit in the one SaveChanges the handler makes.
        role = new FlowOSRole(FlowOSRoles.Host) { NormalizedName = FlowOSRoles.Host.ToUpperInvariant() };
        _db.Roles.Add(role);
        return role;
    }
}
