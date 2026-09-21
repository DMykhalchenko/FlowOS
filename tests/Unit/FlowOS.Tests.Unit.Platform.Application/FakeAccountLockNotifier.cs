// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Identity;

namespace FlowOS.Tests.Unit.Platform.Application;

internal sealed class FakeAccountLockNotifier : IAccountLockNotifier
{
    public List<(Guid AccountId, AccountLockKind Kind, string? Reason)> Locked { get; } = [];
    public List<Guid> Unlocked { get; } = [];
    public AccountNotificationOutcome Outcome { get; set; } = AccountNotificationOutcome.Sent;
    public bool Throws { get; set; }

    public Task<AccountNotificationOutcome> NotifyLockedAsync(
        Guid accountId, AccountLockKind kind, string? reason, CancellationToken cancellationToken)
    {
        if (Throws)
            throw new InvalidOperationException("smtp down");
        Locked.Add((accountId, kind, reason));
        return Task.FromResult(Outcome);
    }

    public Task<AccountNotificationOutcome> NotifyUnlockedAsync(Guid accountId, CancellationToken cancellationToken)
    {
        if (Throws)
            throw new InvalidOperationException("smtp down");
        Unlocked.Add(accountId);
        return Task.FromResult(Outcome);
    }
}
