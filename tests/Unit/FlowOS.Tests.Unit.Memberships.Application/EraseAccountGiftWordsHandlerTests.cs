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

// #12080 (owner, 04.12) — a deleted account's gift words: erased on every settled gift the person bought or activated and on its purchase; a gift still Issued, and a purchase still waiting for its money, keep them.
public sealed class EraseAccountGiftWordsHandlerTests
{
    private static readonly DateTimeOffset Paid = new(2099, 3, 10, 12, 0, 0, TimeSpan.Zero);

    private readonly TenantId _space = TenantId.New();
    private readonly PlatformActorId _deleted = PlatformActorId.New();
    private readonly IMembershipGiftRepository _gifts = Substitute.For<IMembershipGiftRepository>();
    private readonly IMembershipPurchaseRepository _purchases = Substitute.For<IMembershipPurchaseRepository>();

    // No teacher gifts here: those are TeacherGiftWordsErasureTests'.
    private static ITeacherMembershipRepository TeacherStore()
    {
        var teacher = Substitute.For<ITeacherMembershipRepository>();
        teacher.GetGiftsInvolvingAsync(default, default).ReturnsForAnyArgs([]);
        teacher.GetGiftOrdersByIdsAsync([], default).ReturnsForAnyArgs([]);
        teacher.GetGiftOrdersInvolvingAsync(default, default).ReturnsForAnyArgs([]);
        return teacher;
    }

    private MembershipPurchase Bought(PlatformActorId buyer) => MembershipPurchase.RequestGift(
        MembershipPlan.Create(_space, "8 занять", 8, false, 30, 160_000, giftValidMonths: 6), MembershipClientId.New(), buyer, "Марія", "Більше руху", Paid);

    private static MembershipGift Issue(MembershipPurchase purchase) => purchase.IssueGift(GiftCode.New(), Paid, TimeZoneInfo.Utc, Paid);

    private Task<int> Erase() => new EraseAccountGiftWordsHandler(_gifts, _purchases, TeacherStore()).HandleAsync(new EraseAccountGiftWordsCommand(_deleted), CancellationToken.None);

    [Fact]
    public async Task TheBuyersSettledGiftAndCancelledPurchase_LoseTheirWords_AndTheOpenOnesKeepThem()
    {
        var openPurchase = Bought(_deleted);
        var open = Issue(openPurchase);
        var spentPurchase = Bought(_deleted);
        var spent = Issue(spentPurchase);
        spent.Activate(PlatformActorId.New(), MembershipId.New(), Paid.AddDays(1));
        var cancelled = Bought(_deleted);
        cancelled.Cancel("payment.failed", Paid);
        var waiting = Bought(_deleted);
        _gifts.GetInvolvingActorAsync(_deleted, Arg.Any<CancellationToken>()).Returns([open, spent]);
        _purchases.GetByGiftBuyerAsync(_deleted, Arg.Any<CancellationToken>()).Returns([openPurchase, spentPurchase, cancelled, waiting]);

        var erased = await Erase();

        Assert.Equal(1, erased);
        Assert.Equal(("Марія", "Більше руху"), (open.RecipientName, open.Wish));
        Assert.Equal(("Марія", "Більше руху"), (openPurchase.GiftRecipientName, openPurchase.GiftWish));
        Assert.Equal("Марія", waiting.GiftRecipientName);
        Assert.Equal((MembershipGift.ErasedRecipientName, (string?)null), (spent.RecipientName, spent.Wish));
        Assert.Equal((MembershipGift.ErasedRecipientName, (string?)null), (spentPurchase.GiftRecipientName, spentPurchase.GiftWish));
        Assert.Equal(MembershipGift.ErasedRecipientName, cancelled.GiftRecipientName);
        await _purchases.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AGiftTheDeletedPersonActivated_LosesItsWords_OnTheOtherBuyersPurchaseToo()
    {
        var purchase = Bought(PlatformActorId.New());
        var gift = Issue(purchase);
        gift.Activate(_deleted, MembershipId.New(), Paid.AddDays(1));
        _gifts.GetInvolvingActorAsync(_deleted, Arg.Any<CancellationToken>()).Returns([gift]);
        _purchases.GetByGiftBuyerAsync(_deleted, Arg.Any<CancellationToken>()).Returns([]);
        _purchases.GetByIdsAsync(_space, Arg.Is<IReadOnlyCollection<MembershipPurchaseId>>(ids => ids.Single() == purchase.Id), Arg.Any<CancellationToken>()).Returns([purchase]);

        await Erase();

        Assert.Equal(MembershipGift.ErasedRecipientName, gift.RecipientName);
        Assert.Equal((MembershipGift.ErasedRecipientName, (string?)null), (purchase.GiftRecipientName, purchase.GiftWish));
    }
}
