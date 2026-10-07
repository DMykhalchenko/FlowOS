// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Merges;

namespace FlowOS.Modules.Platform.Application.Merges;

/// <summary>
/// Everything <see cref="MergeAccountsHandler"/> needs from the Platform module's own data, sharing the
/// unit of work with the operator audit trail (ADR-0022) exactly as <c>IAccountControlStore</c> does — one
/// <see cref="SaveChangesAsync"/> commits the merge row, the account changes and the audit entry together.
/// </summary>
public interface IAccountMergeStore
{
    Task<FlowOSUser?> FindAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>An <see cref="AccountMerge"/> already <see cref="AccountMergeStatus.InProgress"/> for this
    /// unordered pair — <c>identity_repair.merge_in_progress</c>. In this slice a merge's own (Platform-
    /// local) step always completes synchronously in the same call that starts it, so this only catches a
    /// genuinely concurrent double-submit, not a long-running one.</summary>
    Task<bool> HasMergeInProgressAsync(Guid accountIdA, Guid accountIdB, CancellationToken cancellationToken);

    /// <summary>An <see cref="AccountMerge"/> already <see cref="AccountMergeStatus.InProgress"/> in which
    /// this account is EITHER party, whoever the other one is — what a release asks, since it has no pair
    /// to name. <see cref="HasMergeInProgressAsync"/> cannot answer it: called with the same id twice it
    /// matches nothing, because a merge never has survivor == retired (#7013).</summary>
    Task<bool> HasMergeInProgressInvolvingAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>Either account holds a platform-privileged role (<see cref="FlowOSRoles.PlatformRoles"/>)
    /// or the <see cref="FlowOSRoles.Host"/> tenant-owner facet — DEC-137 §5's role/tenant-owner-membership
    /// conflict. <c>Teacher</c>/<c>Student</c> are deliberately excluded: DEC-137 names roles and
    /// tenant-owner membership, not every facet a person may wear.</summary>
    Task<bool> HasPrivilegedRoleConflictAsync(Guid survivorAccountId, Guid retiredAccountId, CancellationToken cancellationToken);

    /// <summary>The single account holds a platform-privileged role or the <see cref="FlowOSRoles.Host"/>
    /// facet — the same set as <see cref="HasPrivilegedRoleConflictAsync"/>, asked of one account.</summary>
    Task<bool> HasPrivilegedRoleAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>Reassigns every external-login row (<c>AspNetUserLogins</c>) from the retired account to
    /// the survivor — DEC-137 §4, unconditional move.</summary>
    Task MoveExternalLoginsAsync(Guid survivorAccountId, Guid retiredAccountId, CancellationToken cancellationToken);

    /// <summary>Deletes every external-login row (<c>AspNetUserLogins</c>) belonging to the released
    /// empty duplicate — #7009 / DEC-137 §9. Unlike a merge there is no survivor to move them to, so a
    /// release drops them: the row is a permanent tombstone nobody can sign in with, and leaving its
    /// <c>(LoginProvider, ProviderKey)</c> occupied would keep the real account from linking the same
    /// Google/Facebook identity. Staged into the same unit of work as <see cref="SaveChangesAsync"/> so
    /// the delete, the key release and the audit entry commit together or not at all (ADR-0022).</summary>
    Task DeleteExternalLoginsAsync(Guid accountId, CancellationToken cancellationToken);

    void Add(AccountMerge merge);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
