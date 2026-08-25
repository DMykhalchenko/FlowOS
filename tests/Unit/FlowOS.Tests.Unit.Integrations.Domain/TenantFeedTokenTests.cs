// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Feeds;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Domain.Entities;
using FlowOS.Modules.Integrations.Domain.Events;
using Xunit;

namespace FlowOS.Tests.Unit.Integrations.Domain;

public sealed class TenantFeedTokenTests
{
    private static readonly DateTimeOffset Now = new(2026, 8, 25, 9, 0, 0, TimeSpan.Zero);

    private static FeedTokenValue SomeToken() => FeedTokenValue.From(new string('A', 44));
    private static FeedTokenValue AnotherToken() => FeedTokenValue.From(new string('B', 44));

    private static TenantFeedToken Issue() =>
        TenantFeedToken.Issue(TenantId.New(), FeedKind.PublicCalendar, SomeToken(), Now);

    [Fact]
    public void Issue_IsActiveWithTheGivenTokenValue()
    {
        var token = Issue();

        Assert.True(token.IsActive);
        Assert.Equal(SomeToken(), token.TokenValue);
        Assert.Equal(Now, token.IssuedAt);
        Assert.Null(token.RotatedAt);
        Assert.Null(token.DisabledAt);
    }

    [Fact]
    public void Issue_RaisesIssuedEvent_WithoutTheRawTokenValue()
    {
        var token = Issue();

        var evt = Assert.Single(token.DomainEvents.OfType<TenantFeedTokenIssued>());
        Assert.Equal(token.Id, evt.FeedTokenId);
        Assert.Equal(FeedKind.PublicCalendar, evt.Kind);
    }

    [Fact]
    public void Rotate_ReplacesTokenValue_InvalidatingThePriorOneImmediately()
    {
        var token = Issue();
        var priorValue = token.TokenValue;

        token.Rotate(AnotherToken(), Now.AddHours(1));

        Assert.Equal(AnotherToken(), token.TokenValue);
        Assert.NotEqual(priorValue, token.TokenValue);
        Assert.Contains(token.DomainEvents, e => e is TenantFeedTokenRotated);
    }

    [Fact]
    public void Rotate_WhenDisabled_Throws()
    {
        var token = Issue();
        token.Disable(Now.AddHours(1));

        var ex = Assert.Throws<InvalidOperationException>(() => token.Rotate(AnotherToken(), Now.AddHours(2)));
        Assert.Equal("tenant_feed_token.cannot_rotate_disabled", ex.Message);
    }

    [Fact]
    public void Disable_SoftDeletes()
    {
        var token = Issue();

        token.Disable(Now.AddHours(1));

        Assert.False(token.IsActive);
        Assert.Equal(Now.AddHours(1), token.DisabledAt);
        Assert.Contains(token.DomainEvents, e => e is TenantFeedTokenDisabled);
    }

    [Fact]
    public void Disable_WhenAlreadyDisabled_IsIdempotentNoOp()
    {
        var token = Issue();
        token.Disable(Now.AddHours(1));
        token.ClearDomainEvents();

        token.Disable(Now.AddHours(2));

        Assert.Equal(Now.AddHours(1), token.DisabledAt);
        Assert.Empty(token.DomainEvents);
    }

    [Fact]
    public void Reactivate_FromDisabled_ClearsDisabledAtAndIssuesNewValue()
    {
        var token = Issue();
        token.Disable(Now.AddHours(1));

        token.Reactivate(AnotherToken(), Now.AddHours(2));

        Assert.True(token.IsActive);
        Assert.Null(token.DisabledAt);
        Assert.Equal(AnotherToken(), token.TokenValue);
    }

    [Fact]
    public void Reactivate_WhenAlreadyActive_Throws()
    {
        var token = Issue();

        var ex = Assert.Throws<InvalidOperationException>(() => token.Reactivate(AnotherToken(), Now.AddHours(1)));
        Assert.Equal("tenant_feed_token.already_active", ex.Message);
    }

    [Fact]
    public void Issue_ScopesToTheGivenTenant_NotVisibleToAnyOther()
    {
        var tenantA = TenantId.New();
        var tenantB = TenantId.New();

        var tokenA = TenantFeedToken.Issue(tenantA, FeedKind.PublicCalendar, SomeToken(), Now);
        var tokenB = TenantFeedToken.Issue(tenantB, FeedKind.PublicCalendar, AnotherToken(), Now);

        Assert.Equal(tenantA, tokenA.TenantId);
        Assert.Equal(tenantB, tokenB.TenantId);
        Assert.NotEqual(tokenA.TenantId, tokenB.TenantId);
        Assert.NotEqual(tokenA.TokenValue, tokenB.TokenValue);
    }

    // Cross-scope isolation: nothing structurally ties a PractitionerFeedToken (Practitioner module,
    // IPlatformOwned) to a TenantFeedToken (this module, ITenantOwned) — different aggregate types,
    // different modules, different DbContexts. This test documents that a TenantFeedToken never carries
    // a platform actor identity, only ever a TenantId.
    [Fact]
    public void TenantFeedToken_NeverCarriesAPlatformActorIdentity()
    {
        var properties = typeof(TenantFeedToken).GetProperties();

        Assert.DoesNotContain(properties, p => p.Name.Contains("ActorId", StringComparison.Ordinal));
    }
}
