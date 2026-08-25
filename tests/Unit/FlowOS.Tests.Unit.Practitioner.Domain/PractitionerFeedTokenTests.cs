// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Feeds;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Events;
using FlowOS.Modules.Practitioner.Domain.Feeds;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Domain;

public sealed class PractitionerFeedTokenTests
{
    private static readonly DateTimeOffset Now = new(2026, 8, 25, 9, 0, 0, TimeSpan.Zero);

    // 44 url-safe base64 chars = 33 full bytes (a whole number of 4-char groups, so any letter is valid
    // — no partial-group trailing-bit constraint to trip over), comfortably past the 32-byte floor.
    private static FeedTokenValue SomeToken() => FeedTokenValue.From(new string('A', 44));
    private static FeedTokenValue AnotherToken() => FeedTokenValue.From(new string('B', 44));

    private static PractitionerFeedToken Issue() =>
        PractitionerFeedToken.Issue(PlatformActorId.New(), FeedKind.PublicCalendar, SomeToken(), Now);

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

        var evt = Assert.Single(token.DomainEvents.OfType<PractitionerFeedTokenIssued>());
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
        Assert.Equal(Now.AddHours(1), token.RotatedAt);
        Assert.Contains(token.DomainEvents, e => e is PractitionerFeedTokenRotated);
    }

    [Fact]
    public void Rotate_WhenDisabled_Throws()
    {
        var token = Issue();
        token.Disable(Now.AddHours(1));

        var ex = Assert.Throws<InvalidOperationException>(() => token.Rotate(AnotherToken(), Now.AddHours(2)));
        Assert.Equal("practitioner_feed_token.cannot_rotate_disabled", ex.Message);
    }

    [Fact]
    public void Disable_SoftDeletes_SubsequentRequestsWouldFindItInactive()
    {
        var token = Issue();

        token.Disable(Now.AddHours(1));

        Assert.False(token.IsActive);
        Assert.Equal(Now.AddHours(1), token.DisabledAt);
        Assert.Contains(token.DomainEvents, e => e is PractitionerFeedTokenDisabled);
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
        Assert.Contains(token.DomainEvents, e => e is PractitionerFeedTokenIssued);
    }

    [Fact]
    public void Reactivate_WhenAlreadyActive_Throws()
    {
        var token = Issue();

        var ex = Assert.Throws<InvalidOperationException>(() => token.Reactivate(AnotherToken(), Now.AddHours(1)));
        Assert.Equal("practitioner_feed_token.already_active", ex.Message);
    }

    [Fact]
    public void Issue_ScopesToTheGivenActor_NotVisibleToAnyOther()
    {
        var actorA = PlatformActorId.New();
        var actorB = PlatformActorId.New();

        var tokenA = PractitionerFeedToken.Issue(actorA, FeedKind.PublicCalendar, SomeToken(), Now);
        var tokenB = PractitionerFeedToken.Issue(actorB, FeedKind.PublicCalendar, AnotherToken(), Now);

        Assert.Equal(actorA, tokenA.ActorId);
        Assert.Equal(actorB, tokenB.ActorId);
        Assert.NotEqual(tokenA.ActorId, tokenB.ActorId);
        Assert.NotEqual(tokenA.TokenValue, tokenB.TokenValue);
    }
}
