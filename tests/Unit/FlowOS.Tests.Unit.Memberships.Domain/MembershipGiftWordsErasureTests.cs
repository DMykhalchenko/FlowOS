// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Memberships.Domain;

// #12080 (owner, 04.12) — a deleted account's gift words: kept while the gift is Issued, so it still reaches its recipient; erased once it is activated, expired or refunded.
public sealed class MembershipGiftWordsErasureTests
{
    private static readonly DateTimeOffset Paid = new(2099, 3, 10, 12, 0, 0, TimeSpan.Zero);

    private readonly TenantId _space = TenantId.New();
    private readonly PlatformActorId _buyer = PlatformActorId.New();

    private MembershipPurchase GiftPurchase() => MembershipPurchase.RequestGift(
        MembershipPlan.Create(_space, "8 занять", 8, false, 30, 160_000, giftValidMonths: 6), MembershipClientId.New(), _buyer, "Марія", "Більше руху", Paid);

    private MembershipGift Issued() => GiftPurchase().IssueGift(GiftCode.New(), Paid, TimeZoneInfo.Utc, Paid);

    [Fact]
    public void AnIssuedGift_KeepsItsWords()
    {
        var gift = Issued();

        Assert.False(gift.EraseWordsOnceSettled());
        Assert.Equal(("Марія", "Більше руху"), (gift.RecipientName, gift.Wish));
    }

    public static TheoryData<string> Settlements => new() { "activated", "expired", "refunded" };

    [Theory]
    [MemberData(nameof(Settlements))]
    public void ASettledGift_LosesTheRecipientsNameAndTheWish_AndKeepsItsTerms(string settlement)
    {
        var gift = Issued();
        _ = settlement switch
        {
            "activated" => Do(() => gift.Activate(PlatformActorId.New(), MembershipId.New(), Paid.AddDays(1))),
            "expired" => Do(() => gift.Expire(gift.ValidUntil.AddSeconds(1))),
            _ => Do(() => gift.Refund(Paid.AddDays(1))),
        };

        Assert.True(gift.EraseWordsOnceSettled());
        Assert.Equal((MembershipGift.ErasedRecipientName, (string?)null), (gift.RecipientName, gift.Wish));
        Assert.Equal(("8 занять", _buyer), (gift.PlanName, gift.Buyer));
        Assert.True(gift.EraseWordsOnceSettled());
    }

    [Fact]
    public void AGiftPurchase_LosesItsWords_AndKeepsItsPrice()
    {
        var purchase = GiftPurchase();

        purchase.EraseGiftWords();

        Assert.Equal((MembershipGift.ErasedRecipientName, (string?)null), (purchase.GiftRecipientName, purchase.GiftWish));
        Assert.Equal((160_000L, true), (purchase.PriceKopecks, purchase.IsGift));
    }

    [Fact]
    public void AnOrdinaryPurchase_HasNoGiftWordsToErase()
    {
        var purchase = MembershipPurchase.Request(MembershipPlan.Create(_space, "8 занять", 8, false, 30, 160_000), MembershipClientId.New(), Paid);

        purchase.EraseGiftWords();

        Assert.Null(purchase.GiftRecipientName);
    }

    private static bool Do(Action act)
    {
        act();
        return true;
    }
}
