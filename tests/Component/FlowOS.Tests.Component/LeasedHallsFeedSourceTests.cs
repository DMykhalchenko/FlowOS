using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Feed;
using FlowOS.Web.Leasing;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #5953 — «Оренда приміщень», the grantee's end of the same aggregate «Оренда» reads from the studio's. The
// two facts worth pinning here are the ones a copy of HostLeasesFeedSource would have got wrong: the read
// is keyed on the ACTOR (no tenant anywhere in the call), and the cell carries EVERY status rather than
// only the unanswered offers — a practitioner needs the grants they hold as much as the offers they owe an
// answer to, and the row they just declined must not vanish from under their hand.
public sealed class LeasedHallsFeedSourceTests
{
    private static readonly PlatformActorId Grantee = new(Guid.NewGuid());
    private static readonly TimeProvider Clock = TimeProvider.System;
    private static readonly StudioTime StudioClock = new(new ConfigurationBuilder().Build());

    [Fact]
    public async Task GetAsync_ReadsByActor_NotByTenant()
    {
        var client = Substitute.For<IHostLeaseClient>();
        client.GetForGranteeAsync(Grantee, Arg.Any<CancellationToken>()).Returns([Lease("Proposed")]);

        var items = await new LeasedHallsFeedSource(client, Clock, StudioClock).GetAsync(Grantee, CancellationToken.None);

        Assert.Single(items);
        await client.Received(1).GetForGranteeAsync(Grantee, Arg.Any<CancellationToken>());
        // The control: the studio-scoped read is the one this cell must never make — it would answer about
        // the leases the reader GRANTED, which is the other cell's question.
        await client.DidNotReceiveWithAnyArgs().GetForStudioAsync(default, default);
    }

    [Fact]
    public async Task GetAsync_CarriesEveryStatus_NotOnlyTheUnansweredOnes()
    {
        var client = Substitute.For<IHostLeaseClient>();
        client.GetForGranteeAsync(Grantee, Arg.Any<CancellationToken>())
            .Returns([Lease("Proposed"), Lease("Active"), Lease("Declined"), Lease("Withdrawn"), Lease("Ended")]);

        var items = await new LeasedHallsFeedSource(client, Clock, StudioClock).GetAsync(Grantee, CancellationToken.None);

        Assert.Equal(5, items.Count);
        Assert.Single(items.Cast<LeasedHallFeedItem>(), i => i.NeedsAttention);
        Assert.Single(items.Cast<LeasedHallFeedItem>(), i => i.IsLive);
    }

    // Expiry is a computed read (DEC-098), so every row must be handed ONE instant — two rows of a screen
    // disagreeing about whether the same second has passed is the defect this shape prevents.
    [Fact]
    public async Task GetAsync_HandsEveryRowTheSameInstant()
    {
        var client = Substitute.For<IHostLeaseClient>();
        client.GetForGranteeAsync(Grantee, Arg.Any<CancellationToken>())
            .Returns([Lease("Active"), Lease("Active"), Lease("Active")]);

        var items = await new LeasedHallsFeedSource(client, Clock, StudioClock).GetAsync(Grantee, CancellationToken.None);

        Assert.Single(items.Cast<LeasedHallFeedItem>().Select(i => i.NowUtc).Distinct());
    }

    private static HostLeaseDto Lease(string status)
    {
        var now = DateTimeOffset.UtcNow;
        return new HostLeaseDto(
            Guid.NewGuid(), Guid.NewGuid(), "Sakura Yoga Studio", Grantee.Value,
            GranteeDisplayName: string.Empty, HallId: Guid.NewGuid(), HallName: "Great hall",
            EffectiveFromUtc: now.AddDays(1), EffectiveToUtc: now.AddDays(30),
            RateKopecks: 60000, Status: status, ProposedAt: now,
            AcceptedAt: status == "Active" ? now : null,
            TerminatedAt: status is "Declined" or "Withdrawn" or "Ended" ? now : null,
            EndReasonCode: null);
    }
}
