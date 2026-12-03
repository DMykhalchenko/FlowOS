// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Memberships.Application;

// #12080 (owner, 04.12) — the gift of a deleted buyer loses its words when it settles, on the gift and on its purchase; while Issued it keeps them.
public sealed class EraseSettledGiftWordsHandlerTests
{
    private static readonly DateTimeOffset Paid = new(2099, 3, 10, 12, 0, 0, TimeSpan.Zero);

    private readonly TenantId _space = TenantId.New();
    private readonly IMembershipGiftRepository _gifts = Substitute.For<IMembershipGiftRepository>();
    private readonly IMembershipPurchaseRepository _purchases = Substitute.For<IMembershipPurchaseRepository>();
    private readonly MembershipPurchase _purchase;
    private readonly MembershipGift _gift;

    public EraseSettledGiftWordsHandlerTests()
    {
        _purchase = MembershipPurchase.RequestGift(
            MembershipPlan.Create(_space, "8 занять", 8, false, 30, 160_000, giftValidMonths: 6), MembershipClientId.New(), PlatformActorId.New(), "Марія", "Більше руху", Paid);
        _gift = _purchase.IssueGift(GiftCode.New(), Paid, TimeZoneInfo.Utc, Paid);
        _gifts.FindAsync(_space, _gift.Id, Arg.Any<CancellationToken>()).Returns(_gift);
        _purchases.FindAsync(_purchase.Id, _space, Arg.Any<CancellationToken>()).Returns(_purchase);
    }

    private Task<bool> Erase() => new EraseSettledGiftWordsHandler(_gifts, _purchases).HandleAsync(new EraseSettledGiftWordsCommand(_space, _gift.Id), CancellationToken.None);

    [Fact]
    public async Task ARefundedGift_LosesItsWords_WithItsPurchase()
    {
        _gift.Refund(Paid.AddDays(1));

        Assert.True(await Erase());

        Assert.Equal((MembershipGift.ErasedRecipientName, (string?)null), (_gift.RecipientName, _gift.Wish));
        Assert.Equal((MembershipGift.ErasedRecipientName, (string?)null), (_purchase.GiftRecipientName, _purchase.GiftWish));
        await _purchases.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnIssuedGift_IsLeftAlone()
    {
        Assert.False(await Erase());

        Assert.Equal("Марія", _gift.RecipientName);
        Assert.Equal("Марія", _purchase.GiftRecipientName);
        await _purchases.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }
}
