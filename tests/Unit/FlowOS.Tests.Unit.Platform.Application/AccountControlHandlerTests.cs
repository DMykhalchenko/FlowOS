// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Hiding;
using FlowOS.Modules.Platform.Domain.Identity;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #5976 / DEC-141 — the operator's account controls: reason, the two limits on lock, one audit entry per
// action, and a notification that can fail without undoing a committed lock.
public sealed class AccountControlHandlerTests
{
    private const string Reason = "spam sent in the studio's name";

    private static FlowOSUser NewUser(Guid? id = null)
    {
        var user = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("+380501234567"), "person@example.com");
        if (id is { } fixedId)
            user.Id = fixedId;
        return user;
    }

    private static (AccountControlHandler Handler, FakeAccountControlStore Store, RecordingOperatorAuditRepository Audit, FakeAccountLockNotifier Notifier)
        Build(params FlowOSUser[] users)
    {
        var (handler, store, audit, notifier, _) = BuildWithHiding(users);
        return (handler, store, audit, notifier);
    }

    private static (AccountControlHandler Handler, FakeAccountControlStore Store, RecordingOperatorAuditRepository Audit, FakeAccountLockNotifier Notifier, FakeSubjectHidingStore Hiding)
        BuildWithHiding(params FlowOSUser[] users)
    {
        var store = new FakeAccountControlStore(users);
        var audit = new RecordingOperatorAuditRepository();
        var notifier = new FakeAccountLockNotifier();
        var hiding = new FakeSubjectHidingStore();
        return (new AccountControlHandler(store, audit.Trail(), notifier, hiding, new FixedClock(new DateTimeOffset(2026, 11, 10, 12, 0, 0, TimeSpan.Zero))), store, audit, notifier, hiding);
    }

    // DEC-306 / D34-A2 — the entry says what the account was and what it became: locked, unlocked, marked and cleared as internal.
    [Fact]
    public async Task EveryStateChange_RecordsItsBeforeAndAfter()
    {
        var user = NewUser();
        var (handler, _, audit, _) = Build(user);

        await handler.LockAsync(Lock(user.Id), CancellationToken.None);
        await handler.UnlockAsync(new UnlockAccountCommand(TestOperator.Context, user.Id, Reason), CancellationToken.None);
        await handler.MarkInternalAsync(new MarkAccountInternalCommand(TestOperator.Context, user.Id, Reason), CancellationToken.None);
        await handler.ClearInternalAsync(new ClearAccountInternalCommand(TestOperator.Context, user.Id, Reason), CancellationToken.None);

        Assert.Equal(
            [
                (OperatorAuditFields.UserLocked, "false", "true"),
                (OperatorAuditFields.UserLocked, "true", "false"),
                (OperatorAuditFields.UserInternal, "false", "true"),
                (OperatorAuditFields.UserInternal, "true", "false"),
            ],
            audit.Entries.Select(e => Assert.Single(e.Changes)).Select(c => (c.Field, c.Before, c.After)));
    }

    // #10012 / DEC-139 — the operator's lock is the AccountLock source of the hiding layer: the same unit of work hides the person everywhere, with one event.
    [Fact]
    public async Task Lock_AlsoLocksTheHidingRow_AtLevelEverywhere_InTheSameCommit()
    {
        var user = NewUser();
        var (handler, _, _, _, hiding) = BuildWithHiding(user);

        await handler.LockAsync(Lock(user.Id), CancellationToken.None);

        var row = Assert.Single(hiding.Rows);
        Assert.Equal(PlatformActorId.From(user.Id), row.ActorId);
        Assert.True(row.IsAccountLocked);
        var changed = Assert.IsType<SubjectHidingChanged>(Assert.Single(row.DomainEvents));
        Assert.Equal((HidingLevel.Everywhere, 1L), (changed.Level, changed.Version));
        Assert.Equal(0, hiding.SaveCount);
    }

    [Fact]
    public async Task Lock_OnAPersonAlreadyHiddenFromTheCatalogue_KeepsThatHide_AndRaisesTheLevelToEverywhere()
    {
        var user = NewUser();
        var (handler, _, _, _, hiding) = BuildWithHiding(user);
        var existing = SubjectHiding.For(PlatformActorId.From(user.Id));
        existing.HideFromCatalogue(TestOperator.Context.Actor, DateTimeOffset.UnixEpoch);
        hiding.Add(existing);

        await handler.LockAsync(Lock(user.Id), CancellationToken.None);
        await handler.UnlockAsync(new UnlockAccountCommand(TestOperator.Context, user.Id, Reason), CancellationToken.None);

        Assert.False(existing.IsAccountLocked);
        Assert.True(existing.IsCatalogueHidden);
        Assert.Equal(HidingLevel.Catalogue, existing.EffectiveLevel);
    }

    [Fact]
    public async Task Unlock_ClearsTheAccountLockOnTheHidingRow_AndRaisesTheLevelBack()
    {
        var user = NewUser();
        var (handler, _, _, _, hiding) = BuildWithHiding(user);
        await handler.LockAsync(Lock(user.Id), CancellationToken.None);

        await handler.UnlockAsync(new UnlockAccountCommand(TestOperator.Context, user.Id, Reason), CancellationToken.None);

        var row = Assert.Single(hiding.Rows);
        Assert.False(row.IsAccountLocked);
        Assert.Equal(HidingLevel.None, row.EffectiveLevel);
        Assert.Equal(2L, row.Version);
    }

    // A refused lock leaves no hiding behind: the refusal comes before either change.
    [Fact]
    public async Task ARefusedLock_LeavesNoHidingRow()
    {
        var user = NewUser();
        var (handler, store, _, _, hiding) = BuildWithHiding(user);
        store.LastUsablePlatformOwners.Add(user.Id);

        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.LockAsync(Lock(user.Id), CancellationToken.None));

        Assert.Empty(hiding.Rows);
    }

    // An account an operator locked before the lock drove the hiding layer is mirrored once; a second run finds nothing.
    [Fact]
    public async Task TheBackfill_MirrorsAnAlreadyLockedAccount_Once()
    {
        var locked = NewUser();
        locked.LockByOperator(AccountLockKind.Violation, Reason);
        var free = NewUser();
        var store = new FakeAccountControlStore(locked, free);
        var hiding = new FakeSubjectHidingStore();
        var backfill = new AccountLockHidingBackfill(store, hiding, new FixedClock(DateTimeOffset.UnixEpoch));

        var first = await backfill.RunAsync(CancellationToken.None);
        var second = await backfill.RunAsync(CancellationToken.None);

        Assert.Equal((1, 0), (first, second));
        var row = Assert.Single(hiding.Rows);
        Assert.Equal(PlatformActorId.From(locked.Id), row.ActorId);
        Assert.Equal(HidingLevel.Everywhere, row.EffectiveLevel);
        Assert.Single(row.DomainEvents);
        Assert.Equal(1, hiding.SaveCount);
    }

    private static LockAccountCommand Lock(Guid accountId, AccountLockKind? kind = AccountLockKind.Violation, string reason = Reason) =>
        new(TestOperator.Context, accountId, kind, reason);

    [Fact]
    public async Task Lock_LocksTheAccount_WritesOneAuditEntry_AndCommitsOnce()
    {
        var user = NewUser();
        var (handler, store, audit, _) = Build(user);

        await handler.LockAsync(Lock(user.Id), CancellationToken.None);

        Assert.True(user.IsOperatorLocked);
        Assert.Equal(1, store.SaveCount);
        var entry = Assert.Single(audit.Entries);
        Assert.Equal(OperatorAuditActions.UsersLock, entry.Action);
        Assert.Equal(OperatorAuditSubjectKind.User, entry.SubjectKind);
        Assert.Equal(user.Id, entry.SubjectId);
        Assert.Equal(Reason, entry.Reason);
        Assert.Equal(0, audit.SaveCount);
    }

    [Fact]
    public async Task Lock_ForAViolation_TellsThePersonTheReason()
    {
        var user = NewUser();
        var (handler, _, _, notifier) = Build(user);

        await handler.LockAsync(Lock(user.Id, AccountLockKind.Violation), CancellationToken.None);

        var sent = Assert.Single(notifier.Locked);
        Assert.Equal(AccountLockKind.Violation, sent.Kind);
        Assert.Equal(Reason, sent.Reason);
    }

    // The neutral message is the point of the Compromise kind: the notifier must never be HANDED the words
    // it could then send.
    [Fact]
    public async Task Lock_ForACompromise_HandsTheNotifierNoReason()
    {
        var user = NewUser();
        var (handler, _, audit, notifier) = Build(user);

        await handler.LockAsync(Lock(user.Id, AccountLockKind.Compromise), CancellationToken.None);

        Assert.Null(Assert.Single(notifier.Locked).Reason);
        Assert.Equal(Reason, Assert.Single(audit.Entries).Reason);
        Assert.Equal(Reason, user.OperatorLockReason);
    }

    [Fact]
    public async Task Lock_ReportsWhetherThePersonWasTold()
    {
        var user = NewUser();
        var (handler, _, _, notifier) = Build(user);
        notifier.Outcome = AccountNotificationOutcome.NoChannel;

        var result = await handler.LockAsync(Lock(user.Id), CancellationToken.None);

        Assert.Equal(AccountNotificationOutcome.NoChannel, result.Notification);
    }

    [Fact]
    public async Task Lock_WhenTheNotifierThrows_StaysLocked_AndReportsFailed()
    {
        var user = NewUser();
        var (handler, store, audit, notifier) = Build(user);
        notifier.Throws = true;

        var result = await handler.LockAsync(Lock(user.Id), CancellationToken.None);

        Assert.Equal(AccountNotificationOutcome.Failed, result.Notification);
        Assert.True(user.IsOperatorLocked);
        Assert.Equal(1, store.SaveCount);
        Assert.Single(audit.Entries);
    }

    [Fact]
    public async Task Lock_OnTheOperatorsOwnAccount_IsRefused_AndWritesNothing()
    {
        var self = NewUser(TestOperator.Context.Actor.Value);
        var (handler, store, audit, notifier) = Build(self);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.LockAsync(Lock(self.Id), CancellationToken.None));

        Assert.Equal("identity_control.cannot_lock_self", ex.Message);
        AssertNothingHappened(self, store, audit, notifier);
    }

    [Fact]
    public async Task Lock_OnTheLastUsablePlatformOwner_IsRefused_AndWritesNothing()
    {
        var owner = NewUser();
        var (handler, store, audit, notifier) = Build(owner);
        store.LastUsablePlatformOwners.Add(owner.Id);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.LockAsync(Lock(owner.Id), CancellationToken.None));

        Assert.Equal("identity_control.cannot_lock_last_platform_owner", ex.Message);
        AssertNothingHappened(owner, store, audit, notifier);
    }

    // An owner who is NOT the last one may be locked: the limit protects the platform's last way back in,
    // not the role.
    [Fact]
    public async Task Lock_OnAPlatformOwnerWhoIsNotTheLast_Succeeds()
    {
        var owner = NewUser();
        var (handler, _, _, _) = Build(owner);

        await handler.LockAsync(Lock(owner.Id), CancellationToken.None);

        Assert.True(owner.IsOperatorLocked);
    }

    [Fact]
    public async Task Lock_WithNoKindChosen_IsRefused_AndWritesNothing()
    {
        var user = NewUser();
        var (handler, store, audit, notifier) = Build(user);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.LockAsync(Lock(user.Id, kind: null), CancellationToken.None));

        Assert.Equal("identity_control.compromise_choice_required", ex.Message);
        AssertNothingHappened(user, store, audit, notifier);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("too short")]
    public async Task EveryControl_WithoutAReasonOfTheMinimumLength_IsRefused_AndWritesNothing(string reason)
    {
        var user = NewUser();
        var (handler, store, audit, notifier) = Build(user);
        var operatorContext = TestOperator.Context;
        Func<Task>[] controls =
        [
            () => handler.LockAsync(Lock(user.Id, reason: reason), CancellationToken.None),
            () => handler.UnlockAsync(new UnlockAccountCommand(operatorContext, user.Id, reason), CancellationToken.None),
            () => handler.RevokeAllSessionsAsync(new RevokeAllSessionsCommand(operatorContext, user.Id, reason), CancellationToken.None),
            () => handler.MarkInternalAsync(new MarkAccountInternalCommand(operatorContext, user.Id, reason), CancellationToken.None),
            () => handler.ClearInternalAsync(new ClearAccountInternalCommand(operatorContext, user.Id, reason), CancellationToken.None)
        ];

        foreach (var control in controls)
        {
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(control);
            Assert.Equal("identity_control.reason_required", ex.Message);
        }

        AssertNothingHappened(user, store, audit, notifier);
    }

    [Fact]
    public async Task Lock_OnAnAccountThatDoesNotExist_IsRefused()
    {
        var (handler, store, audit, _) = Build();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.LockAsync(Lock(Guid.NewGuid()), CancellationToken.None));

        Assert.Equal("identity_control.account_not_found", ex.Message);
        Assert.Equal(0, store.SaveCount);
        Assert.Empty(audit.Entries);
    }

    // The aggregate refuses a second lock, and the trail records what CHANGED: a repeat writes no entry.
    [Fact]
    public async Task Lock_OnAnAlreadyLockedAccount_IsRefused_AndWritesNoSecondEntry()
    {
        var user = NewUser();
        var (handler, store, audit, _) = Build(user);
        await handler.LockAsync(Lock(user.Id), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.LockAsync(Lock(user.Id), CancellationToken.None));

        Assert.Equal("user.already_locked", ex.Message);
        Assert.Equal(1, store.SaveCount);
        Assert.Single(audit.Entries);
    }

    [Fact]
    public async Task Unlock_LiftsTheLock_AuditsIt_AndTellsThePerson()
    {
        var user = NewUser();
        var (handler, _, audit, notifier) = Build(user);
        await handler.LockAsync(Lock(user.Id), CancellationToken.None);

        var result = await handler.UnlockAsync(
            new UnlockAccountCommand(TestOperator.Context, user.Id, "resolved with the studio owner"), CancellationToken.None);

        Assert.False(user.IsOperatorLocked);
        Assert.Equal(AccountNotificationOutcome.Sent, result.Notification);
        Assert.Equal(user.Id, Assert.Single(notifier.Unlocked));
        Assert.Equal(OperatorAuditActions.UsersUnlock, audit.Entries[^1].Action);
    }

    [Fact]
    public async Task Unlock_OnAnAccountThatIsNotLocked_IsRefused_AndWritesNothing()
    {
        var user = NewUser();
        var (handler, store, audit, notifier) = Build(user);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.UnlockAsync(new UnlockAccountCommand(TestOperator.Context, user.Id, Reason), CancellationToken.None));

        Assert.Equal("user.not_locked", ex.Message);
        AssertNothingHappened(user, store, audit, notifier);
    }

    // Ending your own sessions removes no one's access (DEC-141 §6), so unlike lock it is not refused.
    [Fact]
    public async Task RevokeAllSessions_OnTheOperatorsOwnAccount_IsAllowed_RotatesTheStamp_AndAudits()
    {
        var self = NewUser(TestOperator.Context.Actor.Value);
        self.EndAllSessions();
        var before = self.SecurityStamp;
        var (handler, store, audit, notifier) = Build(self);

        var result = await handler.RevokeAllSessionsAsync(
            new RevokeAllSessionsCommand(TestOperator.Context, self.Id, Reason), CancellationToken.None);

        Assert.NotEqual(before, self.SecurityStamp);
        Assert.Equal(AccountNotificationOutcome.NotApplicable, result.Notification);
        Assert.Equal(1, store.SaveCount);
        Assert.Equal(OperatorAuditActions.UsersSessionsEnd, Assert.Single(audit.Entries).Action);
        Assert.Empty(notifier.Locked);
    }

    [Fact]
    public async Task MarkInternal_ThenClear_AuditsEachAndReturnsTheAccountToBeingSomeones()
    {
        var user = NewUser();
        var (handler, _, audit, _) = Build(user);

        await handler.MarkInternalAsync(
            new MarkAccountInternalCommand(TestOperator.Context, user.Id, "E2E browser harness account"), CancellationToken.None);
        Assert.True(user.IsInternal);

        await handler.ClearInternalAsync(
            new ClearAccountInternalCommand(TestOperator.Context, user.Id, "handed to a real person"), CancellationToken.None);
        Assert.False(user.IsInternal);

        Assert.Equal(
            [OperatorAuditActions.UsersInternalMark, OperatorAuditActions.UsersInternalClear],
            audit.Entries.Select(e => e.Action));
    }

    private static void AssertNothingHappened(
        FlowOSUser user, FakeAccountControlStore store, RecordingOperatorAuditRepository audit, FakeAccountLockNotifier notifier)
    {
        Assert.False(user.IsOperatorLocked);
        Assert.False(user.IsInternal);
        Assert.Null(user.SecurityStamp);
        Assert.Equal(0, store.SaveCount);
        Assert.Empty(audit.Entries);
        Assert.Empty(notifier.Locked);
        Assert.Empty(notifier.Unlocked);
    }
}
