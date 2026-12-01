// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Memberships.Application;

// D52-X39 (#11551) — the sweep stores Expired one gift at a time and counts only what it saved.
public sealed class ExpireMembershipGiftsHandlerTests
{
    private static readonly DateTimeOffset Sold = new(2026, 11, 27, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Swept = Sold.AddMonths(6).AddDays(1);

    private static MembershipGift Gift() => MembershipGift.Issue(
        TenantId.New(), Guid.NewGuid(), "8 занять", Guid.NewGuid(), PlatformActorId.New(), "Марія", null, 6, GiftCode.New(), Sold, TimeZoneInfo.Utc);

    [Fact]
    public async Task EachDueGiftIsExpiredAndSavedByItself_AndALostRaceIsNotCounted()
    {
        var lost = Gift();
        var saved = Gift();
        var gifts = Substitute.For<IMembershipGiftRepository>();
        gifts.GetIssuedPastDateAsync(Swept, 200, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<MembershipGift>>([lost, saved]));
        gifts.TrySaveConcurrentlyAsync(lost, Arg.Any<CancellationToken>()).Returns(false);
        gifts.TrySaveConcurrentlyAsync(saved, Arg.Any<CancellationToken>()).Returns(true);

        var count = await new ExpireMembershipGiftsHandler(gifts, NullLogger<ExpireMembershipGiftsHandler>.Instance)
            .HandleAsync(new ExpireMembershipGiftsCommand(Swept), CancellationToken.None);

        Assert.Equal(1, count);
        Assert.Equal(GiftState.Expired, saved.State);
        Assert.Equal(Swept, saved.ExpiredAt);
        await gifts.Received(1).TrySaveConcurrentlyAsync(lost, Arg.Any<CancellationToken>());
        await gifts.Received(1).TrySaveConcurrentlyAsync(saved, Arg.Any<CancellationToken>());
    }
}
