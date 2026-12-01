// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.PlatformAdmin;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

public sealed class NewAccountCountsTests
{
    private static readonly DateTimeOffset Anchor = new(2026, 11, 26, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void NoStampedAccountYet_IsNeverComplete()
    {
        Assert.False(new NewAccountCounts(0, 0, null).IsComplete(Anchor.AddDays(-7)));
    }

    [Fact]
    public void FirstStampIsInsideTheWindow_IsNotComplete()
    {
        Assert.False(new NewAccountCounts(3, 1, Anchor.AddDays(-2)).IsComplete(Anchor.AddDays(-7)));
    }

    [Fact]
    public void FirstStampPredatesTheWindow_IsComplete()
    {
        Assert.True(new NewAccountCounts(3, 1, Anchor.AddDays(-9)).IsComplete(Anchor.AddDays(-7)));
    }

    [Fact]
    public async Task Handler_ForwardsTheWindowToTheRepository()
    {
        var accounts = NSubstitute.Substitute.For<IPlatformAdminAccountsRepository>();
        var expected = new NewAccountCounts(5, 2, Anchor.AddDays(-30));
        NSubstitute.SubstituteExtensions.Returns(
            accounts.CountRegisteredAsync(Anchor.AddDays(-7), Anchor, default), expected);

        var result = await new GetNewAccountCountsHandler(accounts)
            .HandleAsync(new GetNewAccountCountsQuery(Anchor.AddDays(-7), Anchor), CancellationToken.None);

        Assert.Equal(expected, result);
    }
}
