using FlowOS.Modules.Platform.Domain.Privacy;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

public class DataExportDeliveryLinkTests
{
    private const string Token = "export-token-for-tests-only";

    [Fact]
    public void Issue_AppliesTheRuledWindowAndUseBudget()
    {
        var now = DateTimeOffset.UtcNow;

        var link = DataExportDeliveryLink.Issue(Token, now);

        Assert.Equal(Token, link.Token);
        Assert.Equal(now.AddDays(7), link.ExpiresAtUtc);
        Assert.Equal(5, link.MaxUses);
        Assert.Equal(0, link.UseCount);
        Assert.Null(link.LastUsedAtUtc);
        Assert.False(link.IsExhausted);
    }

    [Fact]
    public void IsExpired_IsFalseExactlyOnTheBoundaryAndTrueJustAfter()
    {
        var now = DateTimeOffset.UtcNow;
        var link = DataExportDeliveryLink.Issue(Token, now);

        Assert.False(link.IsExpired(link.ExpiresAtUtc));
        Assert.True(link.IsExpired(link.ExpiresAtUtc.AddTicks(1)));
    }

    [Fact]
    public void Consume_CountsTheUseAndStampsIt()
    {
        var now = DateTimeOffset.UtcNow;
        var usedAt = now.AddHours(3);

        var link = DataExportDeliveryLink.Issue(Token, now).Consume(usedAt);

        Assert.Equal(1, link.UseCount);
        Assert.Equal(usedAt, link.LastUsedAtUtc);
    }

    [Fact]
    public void Consume_RefusesOnceExpired()
    {
        var now = DateTimeOffset.UtcNow;
        var link = DataExportDeliveryLink.Issue(Token, now);

        var error = Assert.Throws<InvalidOperationException>(() => link.Consume(now.AddDays(7).AddTicks(1)));
        Assert.Equal("privacy.export_link_expired", error.Message);
    }

    [Fact]
    public void Consume_RefusesOnceTheUseBudgetIsSpent()
    {
        var now = DateTimeOffset.UtcNow;
        var link = DataExportDeliveryLink.Issue(Token, now);

        for (var i = 0; i < DataExportDeliveryLink.UseBudget; i++)
            link = link.Consume(now);

        Assert.True(link.IsExhausted);
        var error = Assert.Throws<InvalidOperationException>(() => link.Consume(now));
        Assert.Equal("privacy.export_link_exhausted", error.Message);
    }

    [Fact]
    public void Matches_OnALinkThatNeverPassedThroughIssue_IsFalseRatherThanThrowing()
    {
        DataExportDeliveryLink link = default;

        Assert.False(link.Matches(Token));
        Assert.False(link.IsUsable(DateTimeOffset.UtcNow));
    }

    [Fact]
    public void IsUsable_IsTrueOnlyForAFreshlyIssuedLink()
    {
        var now = DateTimeOffset.UtcNow;
        var link = DataExportDeliveryLink.Issue(Token, now);

        Assert.True(link.IsUsable(now));
        Assert.False(link.IsUsable(now.Add(DataExportDeliveryLink.Lifetime).AddTicks(1)));
    }

    [Fact]
    public void Issue_WithoutAToken_IsRefusedWithADomainKey()
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => DataExportDeliveryLink.Issue("   ", DateTimeOffset.UtcNow));

        Assert.Equal("privacy.export_link_token_required", error.Message);
    }

    [Theory]
    [InlineData(Token, true)]
    [InlineData("export-token-for-tests-onlY", false)]
    [InlineData("export-token-for-tests", false)]
    [InlineData("", false)]
    public void Matches_AcceptsOnlyTheExactToken(string candidate, bool expected)
    {
        var link = DataExportDeliveryLink.Issue(Token, DateTimeOffset.UtcNow);

        Assert.Equal(expected, link.Matches(candidate));
    }
}
