// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Events;
using FlowOS.Modules.Platform.Domain.Merges;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

// #5975, action A / DEC-137.
public sealed class AccountMergeTests
{
    private static readonly PlatformActorId OperatorId = new(Guid.NewGuid());
    private static readonly DateTimeOffset Now = new(2026, 9, 23, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Start_SetsFieldsAndBeginsInProgress()
    {
        var survivor = Guid.NewGuid();
        var retired = Guid.NewGuid();

        var merge = AccountMerge.Start(OperatorId, survivor, retired, "duplicate identity, operator confirmed", Now);

        Assert.Equal(OperatorId, merge.ActorId);
        Assert.Equal(survivor, merge.SurvivorAccountId);
        Assert.Equal(retired, merge.RetiredAccountId);
        Assert.Equal(AccountMergeStatus.InProgress, merge.Status);
        Assert.Equal(Now, merge.StartedAtUtc);
        Assert.Null(merge.CompletedAtUtc);
        Assert.Empty(merge.DomainEvents);
    }

    [Fact]
    public void Start_Throws_WhenSurvivorAndRetiredAreTheSameAccount()
    {
        var accountId = Guid.NewGuid();

        var ex = Assert.Throws<InvalidOperationException>(
            () => AccountMerge.Start(OperatorId, accountId, accountId, "a reason long enough", Now));
        Assert.Equal("identity_repair.not_a_pair", ex.Message);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Start_Throws_WhenReasonIsBlank(string? reason)
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => AccountMerge.Start(OperatorId, Guid.NewGuid(), Guid.NewGuid(), reason!, Now));
        Assert.Equal("identity_repair.reason_required", ex.Message);
    }

    [Fact]
    public void CompletePlatformStep_MarksCompletedAndRaisesPlatformAccountsMerged()
    {
        var survivor = Guid.NewGuid();
        var retired = Guid.NewGuid();
        var merge = AccountMerge.Start(OperatorId, survivor, retired, "a reason long enough", Now);
        var completedAt = Now.AddSeconds(1);

        merge.CompletePlatformStep(completedAt);

        Assert.Equal(AccountMergeStatus.Completed, merge.Status);
        Assert.Equal(completedAt, merge.CompletedAtUtc);
        var raised = Assert.Single(merge.DomainEvents);
        var e = Assert.IsType<PlatformAccountsMerged>(raised);
        Assert.Equal(survivor, e.SurvivorAccountId);
        Assert.Equal(retired, e.RetiredAccountId);
        Assert.Equal(merge.Id, e.MergeId);
        Assert.Equal(OperatorId, e.OperatorId);
        Assert.Equal(completedAt, e.OccurredAtUtc);
    }

    [Fact]
    public void CompletePlatformStep_Throws_WhenCalledTwice()
    {
        var merge = AccountMerge.Start(OperatorId, Guid.NewGuid(), Guid.NewGuid(), "a reason long enough", Now);
        merge.CompletePlatformStep(Now);

        var ex = Assert.Throws<InvalidOperationException>(() => merge.CompletePlatformStep(Now));
        Assert.Equal("identity_repair.merge_in_progress", ex.Message);
    }
}
