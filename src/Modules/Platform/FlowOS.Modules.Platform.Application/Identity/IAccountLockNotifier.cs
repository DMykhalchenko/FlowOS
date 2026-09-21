// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;

namespace FlowOS.Modules.Platform.Application.Identity;

/// <summary>
/// Tells the PERSON that their account was locked or unlocked (DEC-141 §4). Email first, Telegram as the
/// fallback. Implemented in the host, which owns the channels; a port here so the handler can be tested
/// without either. Contract: it does not throw — a failed delivery is <see cref="AccountNotificationOutcome.Failed"/>,
/// because the lock has already been committed and must not be undone by a mail server.
/// </summary>
public interface IAccountLockNotifier
{
    /// <param name="reason">The operator's words — passed for a <see cref="AccountLockKind.Violation"/> lock only.
    /// For a Compromise lock the notifier is handed null and must send the neutral text.</param>
    Task<AccountNotificationOutcome> NotifyLockedAsync(
        Guid accountId, AccountLockKind kind, string? reason, CancellationToken cancellationToken);

    Task<AccountNotificationOutcome> NotifyUnlockedAsync(Guid accountId, CancellationToken cancellationToken);
}
