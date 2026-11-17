// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Application.Hiding;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Hiding;
using FlowOS.Modules.Platform.Domain.Identity;

namespace FlowOS.Modules.Platform.Application.Identity;

// #5976 / DEC-141 — the five operator account controls. Authorization (the in-page PlatformAdmin gate) is
// the caller's, as for every /platform client; what is enforced HERE is what only the request that acts can
// re-prove: the reason, the two limits on lock, and the audit entry staged in the same unit of work as the
// change, so a control that is not audited does not happen.
public sealed class AccountControlHandler
{
    private readonly IAccountControlStore _store;
    private readonly OperatorAuditTrail _audit;
    private readonly IAccountLockNotifier _notifier;
    private readonly ISubjectHidingStore _hiding;
    private readonly TimeProvider _clock;

    public AccountControlHandler(IAccountControlStore store, OperatorAuditTrail audit, IAccountLockNotifier notifier, ISubjectHidingStore hiding, TimeProvider clock)
    {
        _store = store;
        _audit = audit;
        _notifier = notifier;
        _hiding = hiding;
        _clock = clock;
    }

    // DEC-306 — a yes/no state of the account, said as «true» / «false» on each side.
    private static IReadOnlyList<OperatorAuditFieldChange> Flag(string field, bool before, bool after) =>
        [new(field, before ? OperatorAuditFields.True : OperatorAuditFields.False, after ? OperatorAuditFields.True : OperatorAuditFields.False)];

    public async Task<AccountControlResult> LockAsync(LockAccountCommand command, CancellationToken cancellationToken)
    {
        var reason = RequireReason(command.Reason);
        // Nothing is defaulted: a default would make the neutral message an accident in one direction.
        var kind = command.Kind ?? throw new InvalidOperationException("identity_control.compromise_choice_required");
        if (command.Operator.Actor.Value == command.AccountId)
            throw new InvalidOperationException("identity_control.cannot_lock_self");

        var user = await FindAsync(command.AccountId, cancellationToken).ConfigureAwait(false);
        if (await _store.IsLastUsablePlatformOwnerAsync(command.AccountId, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException("identity_control.cannot_lock_last_platform_owner");

        user.LockByOperator(kind, reason);
        await LockHidingAsync(user.Id, command.Operator.Actor, cancellationToken).ConfigureAwait(false);
        _audit.StageChange(command.Operator, OperatorAuditActions.UsersLock, OperatorAuditSubjectKind.User, user.Id, null, reason,
            Flag(OperatorAuditFields.UserLocked, before: false, after: true));
        await _store.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // Committed. A Compromise lock hands the notifier NO reason — the neutral text is the notifier's,
        // and the one place the person could otherwise be shown the operator's words is closed here.
        var outcome = await NotifyAsync(
            () => _notifier.NotifyLockedAsync(
                user.Id, kind, kind == AccountLockKind.Violation ? user.OperatorLockReason : null, cancellationToken));
        return new AccountControlResult(outcome);
    }

    public async Task<AccountControlResult> UnlockAsync(UnlockAccountCommand command, CancellationToken cancellationToken)
    {
        var reason = RequireReason(command.Reason);
        var user = await FindAsync(command.AccountId, cancellationToken).ConfigureAwait(false);

        user.UnlockByOperator();
        await ClearHidingAsync(user.Id, cancellationToken).ConfigureAwait(false);
        _audit.StageChange(command.Operator, OperatorAuditActions.UsersUnlock, OperatorAuditSubjectKind.User, user.Id, null, reason,
            Flag(OperatorAuditFields.UserLocked, before: true, after: false));
        await _store.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        var outcome = await NotifyAsync(() => _notifier.NotifyUnlockedAsync(user.Id, cancellationToken));
        return new AccountControlResult(outcome);
    }

    // Allowed on the operator's OWN account (DEC-141 §6): ending your own sessions removes no one's access.
    public async Task<AccountControlResult> RevokeAllSessionsAsync(
        RevokeAllSessionsCommand command, CancellationToken cancellationToken)
    {
        var reason = RequireReason(command.Reason);
        var user = await FindAsync(command.AccountId, cancellationToken).ConfigureAwait(false);

        user.EndAllSessions();
        _audit.StageChange(command.Operator, OperatorAuditActions.UsersSessionsEnd, OperatorAuditSubjectKind.User, user.Id, null, reason);
        await _store.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return new AccountControlResult(AccountNotificationOutcome.NotApplicable);
    }

    public async Task<AccountControlResult> MarkInternalAsync(
        MarkAccountInternalCommand command, CancellationToken cancellationToken)
    {
        var reason = RequireReason(command.Reason);
        var user = await FindAsync(command.AccountId, cancellationToken).ConfigureAwait(false);

        user.MarkInternal(reason);
        _audit.StageChange(command.Operator, OperatorAuditActions.UsersInternalMark, OperatorAuditSubjectKind.User, user.Id, null, reason,
            Flag(OperatorAuditFields.UserInternal, before: false, after: true));
        await _store.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return new AccountControlResult(AccountNotificationOutcome.NotApplicable);
    }

    public async Task<AccountControlResult> ClearInternalAsync(
        ClearAccountInternalCommand command, CancellationToken cancellationToken)
    {
        var reason = RequireReason(command.Reason);
        var user = await FindAsync(command.AccountId, cancellationToken).ConfigureAwait(false);

        user.ClearInternal();
        _audit.StageChange(command.Operator, OperatorAuditActions.UsersInternalClear, OperatorAuditSubjectKind.User, user.Id, null, reason,
            Flag(OperatorAuditFields.UserInternal, before: true, after: false));
        await _store.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return new AccountControlResult(AccountNotificationOutcome.NotApplicable);
    }

    // #10012 / DEC-139 §1, DEC-141 — the operator's lock is the AccountLock SOURCE of the hiding layer: the same unit of work
    // that locks the account hides the person everywhere, and publishes one SubjectHidingChanged. The account id IS the
    // person's PlatformActorId. «Already locked» on the hiding row is not an error here: a lock the backfill had mirrored
    // first, or a retried request, must not turn a valid operator action into a refusal.
    private async Task LockHidingAsync(Guid accountId, PlatformActorId by, CancellationToken cancellationToken)
    {
        var actorId = PlatformActorId.From(accountId);
        var hiding = await _hiding.FindAsync(actorId, cancellationToken).ConfigureAwait(false);
        if (hiding is null)
        {
            hiding = SubjectHiding.For(actorId);
            _hiding.Add(hiding);
        }

        if (!hiding.IsAccountLocked)
            hiding.LockAccount(by, _clock.GetUtcNow());
    }

    private async Task ClearHidingAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var hiding = await _hiding.FindAsync(PlatformActorId.From(accountId), cancellationToken).ConfigureAwait(false);
        if (hiding is { IsAccountLocked: true })
            hiding.ClearAccountLock(_clock.GetUtcNow());
    }

    private static string RequireReason(string? reason)
    {
        var trimmed = reason?.Trim();
        if (trimmed is null || trimmed.Length < AccountControlRules.MinReasonLength)
            throw new InvalidOperationException("identity_control.reason_required");
        return trimmed;
    }

    private async Task<FlowOSUser> FindAsync(Guid accountId, CancellationToken cancellationToken) =>
        await _store.FindAsync(accountId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("identity_control.account_not_found");

    // The change is already committed; a notifier that throws despite its contract must not turn a
    // successful lock into an error the operator would answer by locking again.
    private static async Task<AccountNotificationOutcome> NotifyAsync(Func<Task<AccountNotificationOutcome>> send)
    {
        try
        {
            return await send().ConfigureAwait(false);
        }
        catch (Exception)
        {
            return AccountNotificationOutcome.Failed;
        }
    }
}
