// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;

namespace FlowOS.Modules.Platform.Application.Identity;

/// <summary>
/// What the review-account handler needs from the identity store (DEC-401). It shares the unit of work with the
/// operator audit trail (ADR-0022), so a change and its audit entry commit together or not at all.
/// </summary>
public interface IReviewAccountStore
{
    Task<FlowOSUser?> FindByEmailAsync(string email, CancellationToken cancellationToken);

    /// <summary>The account id when <paramref name="email"/> names an account that may operate the platform
    /// (PlatformOwner or PlatformAdmin), otherwise null. The command names its operator, so the audit entry says who.</summary>
    Task<Guid?> FindPlatformOperatorIdAsync(string email, CancellationToken cancellationToken);

    /// <summary>The hash of <paramref name="password"/> after the host's password policy has accepted it. Throws
    /// <c>user.review_account_password_rejected</c> without ever repeating the password.</summary>
    Task<string> HashPasswordAsync(FlowOSUser user, string password, CancellationToken cancellationToken);

    /// <summary>Saves a new account together with any staged audit entry.</summary>
    Task AddAsync(FlowOSUser user, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
