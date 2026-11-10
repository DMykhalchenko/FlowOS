// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Platform.Infrastructure.Identity;

// Resolves the same scoped PlatformDbContext the operator audit trail stages into, on purpose: the handler
// changes the account, stages its audit entry, and this SaveChangesAsync commits both in ONE transaction
// (ADR-0022 §1). A second context here would make «audited» a promise instead of a property.
internal sealed class AccountControlStore : IAccountControlStore
{
    private readonly PlatformDbContext _db;

    public AccountControlStore(PlatformDbContext db) => _db = db;

    public Task<FlowOSUser?> FindAsync(Guid accountId, CancellationToken cancellationToken) =>
        _db.Set<FlowOSUser>().FirstOrDefaultAsync(u => u.Id == accountId, cancellationToken);

    public async Task<bool> IsLastUsablePlatformOwnerAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var ownerRole = FlowOSRoles.PlatformOwner.ToUpperInvariant();
        var ownerRoleId = await _db.Roles
            .Where(r => r.NormalizedName == ownerRole)
            .Select(r => (Guid?)r.Id)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        if (ownerRoleId is null)
            return false;

        var holdsRole = await _db.UserRoles
            .AnyAsync(ur => ur.UserId == accountId && ur.RoleId == ownerRoleId, cancellationToken)
            .ConfigureAwait(false);
        if (!holdsRole)
            return false;

        // «Usable» = could still sign in: not locked by an operator and not inside an Identity lockout.
        // Stricter than «the only holder» on purpose — see IAccountControlStore.
        var now = DateTimeOffset.UtcNow;
        var anotherUsableOwner = await (
                from ur in _db.UserRoles
                join u in _db.Set<FlowOSUser>() on ur.UserId equals u.Id
                where ur.RoleId == ownerRoleId
                      && ur.UserId != accountId
                      && u.OperatorLockKind == null
                      && (u.LockoutEnd == null || u.LockoutEnd <= now)
                select u.Id)
            .AnyAsync(cancellationToken)
            .ConfigureAwait(false);

        return !anotherUsableOwner;
    }

    public async Task<IReadOnlyList<Guid>> OperatorLockedAccountIdsAsync(CancellationToken cancellationToken) =>
        await _db.Set<FlowOSUser>()
            .AsNoTracking()
            .Where(u => u.OperatorLockKind != null)
            .Select(u => u.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => _db.SaveChangesAsync(cancellationToken);
}
