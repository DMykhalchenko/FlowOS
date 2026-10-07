// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Merges;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Merges;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #5975, action A / DEC-137. What this handler enforces is Platform-local: the role/tenant-owner conflict,
// the concurrent-merge-in-progress guard, and the moves it alone can make (external logins, email, disabling
// the retired row). Emptiness and the practitioner-profile conflict are re-proved by the Web-layer caller
// BEFORE this handler is reached (ADR-0014 split) — not this handler's job, so not tested here.
public sealed class MergeAccountsHandlerTests
{
    private const string Reason = "duplicate identity, DEC-137 pair confirmed";

    private static FlowOSUser NewUser(string? email = null)
    {
        var user = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("+380501234567"), email);
        return user;
    }

    private static (MergeAccountsHandler Handler, FakeAccountMergeStore Store, RecordingOperatorAuditRepository Audit)
        Build(params FlowOSUser[] users)
    {
        var store = new FakeAccountMergeStore(users);
        var audit = new RecordingOperatorAuditRepository();
        return (new MergeAccountsHandler(store, audit.Trail()), store, audit);
    }

    private static MergeAccountsCommand Merge(Guid survivorId, Guid retiredId, string reason = Reason) =>
        new(TestOperator.Context, survivorId, retiredId, reason);

    [Fact]
    public async Task HandleAsync_MovesLoginsAndEmail_RetiresTheOtherAccount_AndAuditsOnce()
    {
        var survivor = NewUser();
        var retired = NewUser("retired@example.com");
        var (handler, store, audit) = Build(survivor, retired);

        var result = await handler.HandleAsync(Merge(survivor.Id, retired.Id), CancellationToken.None);

        Assert.Equal("retired@example.com", survivor.Email);
        Assert.True(retired.IsRetiredByMerge);
        Assert.Equal(result.MergeId, retired.RetiredByMergeId);
        Assert.Equal((survivor.Id, retired.Id), Assert.Single(store.MovedLogins));
        Assert.Equal(1, store.SaveCount);
        var entry = Assert.Single(audit.Entries);
        Assert.Equal(OperatorAuditActions.UsersMerge, entry.Action);
        Assert.Equal(survivor.Id, entry.SubjectId);
        var merge = Assert.Single(store.Merges);
        Assert.Equal(AccountMergeStatus.Completed, merge.Status);
    }

    [Fact]
    public async Task HandleAsync_WhenSurvivorAlreadyHasAnEmail_DoesNotOverwriteIt()
    {
        var survivor = NewUser("survivor@example.com");
        var retired = NewUser("retired@example.com");
        var (handler, _, _) = Build(survivor, retired);

        await handler.HandleAsync(Merge(survivor.Id, retired.Id), CancellationToken.None);

        Assert.Equal("survivor@example.com", survivor.Email);
    }

    [Fact]
    public async Task HandleAsync_WhenAPairAlreadyHasAMergeInProgress_IsRefused_AndWritesNothing()
    {
        var survivor = NewUser();
        var retired = NewUser();
        var (handler, store, audit) = Build(survivor, retired);
        store.Merges.Add(AccountMerge.Start(TestOperator.Context.Actor, survivor.Id, retired.Id, Reason, DateTimeOffset.UtcNow));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(Merge(survivor.Id, retired.Id), CancellationToken.None));

        Assert.Equal("identity_repair.merge_in_progress", ex.Message);
        Assert.Equal(0, store.SaveCount);
        Assert.Empty(audit.Entries);
        Assert.False(retired.IsRetiredByMerge);
    }

    [Fact]
    public async Task HandleAsync_WhenBothAccountsHoldAPrivilegedRole_IsRefused_AndWritesNothing()
    {
        var survivor = NewUser();
        var retired = NewUser();
        var (handler, store, audit) = Build(survivor, retired);
        store.PrivilegedRoleHolders.Add(survivor.Id);
        store.PrivilegedRoleHolders.Add(retired.Id);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(Merge(survivor.Id, retired.Id), CancellationToken.None));

        Assert.Equal("identity_repair.role_conflict", ex.Message);
        Assert.Equal(0, store.SaveCount);
        Assert.Empty(audit.Entries);
        Assert.False(retired.IsRetiredByMerge);
    }

    // EITHER side refuses, not only both — the retired account is always disabled regardless of which
    // side holds the role, and DEC-137 §4 marks a privileged role "conflict — never moved automatically"
    // (dropped, not transferred). A merge that let a solely-retired-side privileged role through would
    // silently, irreversibly disable it (DEC-137 §2: no undo). Found in review of PR #6105 — this test
    // originally asserted the opposite (a real bug: the store's own query checked AND, not OR; #6112).
    [Fact]
    public async Task HandleAsync_WhenOnlyTheRetiredAccountHoldsAPrivilegedRole_IsRefused_AndWritesNothing()
    {
        var survivor = NewUser();
        var retired = NewUser();
        var (handler, store, audit) = Build(survivor, retired);
        store.PrivilegedRoleHolders.Add(retired.Id);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(Merge(survivor.Id, retired.Id), CancellationToken.None));

        Assert.Equal("identity_repair.role_conflict", ex.Message);
        Assert.Equal(0, store.SaveCount);
        Assert.Empty(audit.Entries);
        Assert.False(retired.IsRetiredByMerge);
    }

    [Fact]
    public async Task HandleAsync_WhenOnlyTheSurvivorAccountHoldsAPrivilegedRole_IsRefused_AndWritesNothing()
    {
        var survivor = NewUser();
        var retired = NewUser();
        var (handler, store, audit) = Build(survivor, retired);
        store.PrivilegedRoleHolders.Add(survivor.Id);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(Merge(survivor.Id, retired.Id), CancellationToken.None));

        Assert.Equal("identity_repair.role_conflict", ex.Message);
        Assert.Equal(0, store.SaveCount);
        Assert.Empty(audit.Entries);
        Assert.False(retired.IsRetiredByMerge);
    }

    [Fact]
    public async Task HandleAsync_WhenSurvivorAndRetiredAreTheSameAccount_IsRefused()
    {
        var user = NewUser();
        var (handler, store, audit) = Build(user);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(Merge(user.Id, user.Id), CancellationToken.None));

        Assert.Equal("identity_repair.not_a_pair", ex.Message);
        Assert.Equal(0, store.SaveCount);
        Assert.Empty(audit.Entries);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("too short")]
    public async Task HandleAsync_WithoutAReasonOfTheMinimumLength_IsRefused_AndWritesNothing(string reason)
    {
        var survivor = NewUser();
        var retired = NewUser();
        var (handler, store, audit) = Build(survivor, retired);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(Merge(survivor.Id, retired.Id, reason), CancellationToken.None));

        Assert.Equal("identity_repair.reason_required", ex.Message);
        Assert.Equal(0, store.SaveCount);
        Assert.Empty(audit.Entries);
        Assert.False(retired.IsRetiredByMerge);
    }

    // #7013 — the survivor receives the retired account's logins and email; one whose keys were released
    // (disabled, empty) or that a merge already retired would be handed them with no way to sign in.
    [Fact]
    public async Task HandleAsync_WhenTheSurvivorIsKeysReleased_IsRefused_AndWritesNothing()
    {
        var survivor = NewUser();
        var retired = NewUser();
        survivor.ReleaseKeys(Guid.NewGuid());
        var (handler, store, audit) = Build(survivor, retired);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(Merge(survivor.Id, retired.Id), CancellationToken.None));

        Assert.Equal("identity_repair.survivor_unavailable", ex.Message);
        Assert.Equal(0, store.SaveCount);
        Assert.Empty(audit.Entries);
        Assert.Empty(store.Merges);
        Assert.Empty(store.MovedLogins);
        Assert.False(retired.IsRetiredByMerge);
    }

    [Fact]
    public async Task HandleAsync_WhenTheSurvivorIsRetiredByAMerge_IsRefused_AndWritesNothing()
    {
        var survivor = NewUser();
        var retired = NewUser();
        survivor.RetireForMerge(Guid.NewGuid());
        var (handler, store, audit) = Build(survivor, retired);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(Merge(survivor.Id, retired.Id), CancellationToken.None));

        Assert.Equal("identity_repair.survivor_unavailable", ex.Message);
        Assert.Equal(0, store.SaveCount);
        Assert.Empty(audit.Entries);
        Assert.Empty(store.Merges);
        Assert.False(retired.IsRetiredByMerge);
    }

    // #6113 — HasMergeInProgressAsync only excludes InProgress, not Completed, and RetireForMerge never
    // clears PhoneNumber, so a retired account can still surface in the duplicate-phone report and a
    // re-submit (double-click, or a retry after an unrelated failure) must not create a SECOND
    // AccountMerge/PlatformAccountsMerged for a pair whose Platform-local step already completed.
    [Fact]
    public async Task HandleAsync_WhenTheRetiredAccountIsAlreadyMerged_IsRefused_AndCreatesNoSecondMerge()
    {
        var survivor = NewUser();
        var retired = NewUser();
        var (handler, store, audit) = Build(survivor, retired);
        await handler.HandleAsync(Merge(survivor.Id, retired.Id), CancellationToken.None);
        Assert.True(retired.IsRetiredByMerge);
        var firstMergeId = retired.RetiredByMergeId;
        audit.Entries.Clear();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(Merge(survivor.Id, retired.Id), CancellationToken.None));

        Assert.Equal("identity_repair.already_merged", ex.Message);
        Assert.Equal(1, store.SaveCount); // only the first HandleAsync's save — the second wrote nothing
        Assert.Empty(audit.Entries);
        Assert.Single(store.Merges); // no second AccountMerge (and so no second PlatformAccountsMerged)
        Assert.Equal(firstMergeId, retired.RetiredByMergeId); // unchanged by the refused retry
    }

    [Fact]
    public async Task HandleAsync_WhenAnAccountDoesNotExist_IsRefused_AndWritesNothing()
    {
        var survivor = NewUser();
        var (handler, store, audit) = Build(survivor);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(Merge(survivor.Id, Guid.NewGuid()), CancellationToken.None));

        Assert.Equal("identity_repair.not_a_pair", ex.Message);
        Assert.Equal(0, store.SaveCount);
        Assert.Empty(audit.Entries);
    }
}
