// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Merges;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Merges;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Platform.Infrastructure.Merges;

// Resolves the same scoped PlatformDbContext the operator audit trail stages into — see AccountControlStore
// for why (ADR-0022 §1: the change and its audit entry commit in one transaction or neither).
internal sealed class AccountMergeStore : IAccountMergeStore
{
    // DEC-137 §5's set: platform-privileged roles plus the Host tenant-owner facet. Teacher/Student are
    // deliberately excluded — see IAccountMergeStore.HasPrivilegedRoleConflictAsync.
    private static readonly IReadOnlyList<string> ConflictRoles =
        [.. FlowOSRoles.PlatformRoles, FlowOSRoles.Host];

    private readonly PlatformDbContext _db;

    public AccountMergeStore(PlatformDbContext db) => _db = db;

    public Task<FlowOSUser?> FindAsync(Guid accountId, CancellationToken cancellationToken) =>
        _db.Set<FlowOSUser>().FirstOrDefaultAsync(u => u.Id == accountId, cancellationToken);

    public async Task<bool> HasMergeInProgressAsync(Guid accountIdA, Guid accountIdB, CancellationToken cancellationToken) =>
        await _db.AccountMerges.AnyAsync(
            m => m.Status == AccountMergeStatus.InProgress
                 && ((m.SurvivorAccountId == accountIdA && m.RetiredAccountId == accountIdB)
                     || (m.SurvivorAccountId == accountIdB && m.RetiredAccountId == accountIdA)),
            cancellationToken).ConfigureAwait(false);

    public async Task<bool> HasPrivilegedRoleConflictAsync(
        Guid survivorAccountId, Guid retiredAccountId, CancellationToken cancellationToken)
    {
        var normalized = ConflictRoles.Select(r => r.ToUpperInvariant()).ToList();
        var conflictRoleIds = await _db.Roles
            .Where(r => normalized.Contains(r.NormalizedName!))
            .Select(r => r.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        if (conflictRoleIds.Count == 0)
            return false;

        var survivorHolds = await _db.UserRoles
            .AnyAsync(ur => ur.UserId == survivorAccountId && conflictRoleIds.Contains(ur.RoleId), cancellationToken)
            .ConfigureAwait(false);
        if (!survivorHolds)
            return false;

        return await _db.UserRoles
            .AnyAsync(ur => ur.UserId == retiredAccountId && conflictRoleIds.Contains(ur.RoleId), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task MoveExternalLoginsAsync(Guid survivorAccountId, Guid retiredAccountId, CancellationToken cancellationToken)
    {
        var logins = await _db.UserLogins
            .Where(l => l.UserId == retiredAccountId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var login in logins)
            login.UserId = survivorAccountId;
    }

    public void Add(AccountMerge merge) => _db.AccountMerges.Add(merge);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => _db.SaveChangesAsync(cancellationToken);
}
