// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;

namespace FlowOS.Modules.Platform.Application.Identity;

/// <summary>
/// The tracked account and the one question the aggregate cannot answer about itself. Shares the unit of
/// work with the operator audit trail (ADR-0022), so <see cref="SaveChangesAsync"/> commits the change and
/// its audit entry together or neither.
/// </summary>
public interface IAccountControlStore
{
    Task<FlowOSUser?> FindAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>
    /// True when this account holds <c>PlatformOwner</c> and NO OTHER holder could still sign in. Deliberately
    /// stricter than «the only holder»: with two owners and one already locked, locking the second leaves the
    /// platform with nobody who can undo it.
    /// </summary>
    Task<bool> IsLastUsablePlatformOwnerAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>The accounts an operator has locked and not unlocked — the set the hiding layer must mirror (#10012).</summary>
    Task<IReadOnlyList<Guid>> OperatorLockedAccountIdsAsync(CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
