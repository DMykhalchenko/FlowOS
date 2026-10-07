// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Merges;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Merges;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #7005 / DEC-137 §4a. Emptiness is re-proved by the Web-layer caller; this handler enforces what only the
// Platform module's data answers: no role on the duplicate, not already retired, a reason, one audit entry.
public sealed class ReleaseEmptyDuplicateHandlerTests
{
    private const string Reason = "empty phone-keyed duplicate of the studio owner, flowos-ops#2257";

    private static (ReleaseEmptyDuplicateHandler Handler, FakeAccountMergeStore Store, RecordingOperatorAuditRepository Audit, FlowOSUser Duplicate)
        Build()
    {
        var duplicate = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("+380501234567"));
        var store = new FakeAccountMergeStore(duplicate);
        var audit = new RecordingOperatorAuditRepository();
        return (new ReleaseEmptyDuplicateHandler(store, audit.Trail()), store, audit, duplicate);
    }

    private static ReleaseEmptyDuplicateCommand Release(Guid id, string reason = Reason) =>
        new(TestOperator.Context, id, reason, EmptinessProven: true);

    [Fact]
    public async Task HandleAsync_FreesTheKeys_AndAuditsOnce()
    {
        var (handler, store, audit, duplicate) = Build();

        await handler.HandleAsync(Release(duplicate.Id), CancellationToken.None);

        Assert.True(duplicate.IsKeysReleased);
        Assert.Null(duplicate.PhoneNumber);
        Assert.NotEqual("+380501234567", duplicate.UserName);
        Assert.Equal(1, store.SaveCount);
        var entry = Assert.Single(audit.Entries);
        Assert.Equal(OperatorAuditActions.UsersReleaseKeys, entry.Action);
        Assert.Equal(duplicate.Id, entry.SubjectId);
    }

    // #7009 — a release has no survivor to move the empty duplicate's external logins to, so it deletes
    // them; otherwise an orphaned AspNetUserLogins row keeps the real account from linking the same
    // Google/Facebook identity. (The real delete against the unique index is the integration test's job.)
    [Fact]
    public async Task HandleAsync_DeletesTheDuplicatesExternalLogins()
    {
        var (handler, store, _, duplicate) = Build();

        await handler.HandleAsync(Release(duplicate.Id), CancellationToken.None);

        Assert.Equal(duplicate.Id, Assert.Single(store.DeletedLogins));
    }

    [Fact]
    public async Task HandleAsync_WhenTheDuplicateHoldsARole_RefusesAndChangesNothing()
    {
        var (handler, store, audit, duplicate) = Build();
        store.PrivilegedRoleHolders.Add(duplicate.Id);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(Release(duplicate.Id), CancellationToken.None));

        Assert.Equal("identity_repair.role_conflict", ex.Message);
        Assert.False(duplicate.IsKeysReleased);
        Assert.Equal("+380501234567", duplicate.PhoneNumber);
        Assert.Empty(audit.Entries);
        Assert.Empty(store.DeletedLogins);
        Assert.Equal(0, store.SaveCount);
    }

    // #7013 — the guard used to ask HasMergeInProgressAsync(dup, dup), which matches nothing because a merge
    // never has survivor == retired. It must refuse a duplicate that is a party to a merge with ANOTHER account.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task HandleAsync_WhenTheDuplicateIsAPartyToAnInProgressMergeWithAnotherAccount_RefusesAndChangesNothing(
        bool duplicateIsSurvivor)
    {
        var (handler, store, audit, duplicate) = Build();
        var other = Guid.NewGuid();
        store.Merges.Add(duplicateIsSurvivor
            ? AccountMerge.Start(TestOperator.Context.Actor, duplicate.Id, other, Reason, DateTimeOffset.UtcNow)
            : AccountMerge.Start(TestOperator.Context.Actor, other, duplicate.Id, Reason, DateTimeOffset.UtcNow));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(Release(duplicate.Id), CancellationToken.None));

        Assert.Equal("identity_repair.merge_in_progress", ex.Message);
        Assert.False(duplicate.IsKeysReleased);
        Assert.Empty(audit.Entries);
        Assert.Empty(store.DeletedLogins);
        Assert.Equal(0, store.SaveCount);
    }

    [Fact]
    public async Task HandleAsync_WhenAlreadyRetired_Refuses()
    {
        var (handler, _, _, duplicate) = Build();
        await handler.HandleAsync(Release(duplicate.Id), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(Release(duplicate.Id), CancellationToken.None));

        Assert.Equal("identity_repair.already_released", ex.Message);
    }

    [Fact]
    public async Task HandleAsync_WithoutAReason_Refuses()
    {
        var (handler, _, _, duplicate) = Build();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(Release(duplicate.Id, " "), CancellationToken.None));

        Assert.Equal("identity_repair.reason_required", ex.Message);
    }

    [Fact]
    public async Task HandleAsync_ForAnUnknownAccount_Refuses()
    {
        var (handler, _, _, _) = Build();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(Release(Guid.NewGuid()), CancellationToken.None));

        Assert.Equal("identity_repair.not_a_pair", ex.Message);
    }

    [Fact]
    public async Task HandleAsync_WithoutEmptinessProof_RefusesAndChangesNothing()
    {
        var (handler, store, _, duplicate) = Build();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new ReleaseEmptyDuplicateCommand(TestOperator.Context, duplicate.Id, Reason, EmptinessProven: false),
            CancellationToken.None));

        Assert.Equal("identity_repair.emptiness_not_proven", ex.Message);
        Assert.False(duplicate.IsKeysReleased);
        Assert.Equal(0, store.SaveCount);
    }
}
