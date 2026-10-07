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

    public async Task<bool> HasMergeInProgressInvolvingAsync(Guid accountId, CancellationToken cancellationToken) =>
        await _db.AccountMerges.AnyAsync(
            m => m.Status == AccountMergeStatus.InProgress
                 && (m.SurvivorAccountId == accountId || m.RetiredAccountId == accountId),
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

        // EITHER side, not both: the retired account is always disabled regardless of which side holds
        // the role, and DEC-137 §4 marks a privileged role "conflict — never moved automatically" (dropped,
        // not transferred). A merge that only checked "both sides hold it" would silently disable a studio's
        // Host account (or a PlatformAdmin) the moment it landed on the RETIRED side — an unrecoverable
        // loss of that role, since DEC-137 §2 forbids undo (found in review of #5975/PR #6105 — the
        // interface's own doc already said "either", the query here mistakenly checked "both"; #6112).
        return await _db.UserRoles
            .AnyAsync(
                ur => (ur.UserId == survivorAccountId || ur.UserId == retiredAccountId) && conflictRoleIds.Contains(ur.RoleId),
                cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<bool> HasPrivilegedRoleAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var normalized = ConflictRoles.Select(r => r.ToUpperInvariant()).ToList();
        return await _db.UserRoles
            .AnyAsync(
                ur => ur.UserId == accountId
                      && _db.Roles.Any(r => r.Id == ur.RoleId && normalized.Contains(r.NormalizedName!)),
                cancellationToken)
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

    public async Task DeleteExternalLoginsAsync(Guid accountId, CancellationToken cancellationToken)
    {
        // Load-then-RemoveRange rather than ExecuteDelete: the delete must be part of the handler's own
        // SaveChangesAsync transaction (ADR-0022), not a separate immediate statement that would commit
        // even if the release itself rolled back.
        var logins = await _db.UserLogins
            .Where(l => l.UserId == accountId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        _db.UserLogins.RemoveRange(logins);
    }

    public void Add(AccountMerge merge) => _db.AccountMerges.Add(merge);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => _db.SaveChangesAsync(cancellationToken);
}
