// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.Events;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Memberships.Domain;

// D52-X39 / DEC-426 (#11551) — a gift is bought through the ordinary purchase: judged and snapshotted before the money, issued when it lands, and never turned into a membership for the payer.
public sealed class MembershipGiftPurchaseTests
{
    private static readonly DateTimeOffset Asked = new(2026, 11, 27, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Paid = Asked.AddMinutes(5);

    private static readonly TenantId Space = TenantId.New();
    private static readonly PlatformActorId Buyer = PlatformActorId.New();

    private static MembershipPlan Plan(int? giftValidMonths = 6) => MembershipPlan.Create(Space, "8 занять", 8, false, 60, 160_000, giftValidMonths: giftValidMonths);

    private static MembershipPurchase Gift(MembershipPlan? plan = null, string? name = " Марія ", string? wish = "  ") =>
        MembershipPurchase.RequestGift(plan ?? Plan(), MembershipClientId.New(), Buyer, name, wish, Asked);

    private static string Refusal(Action action) => Assert.Throws<InvalidOperationException>(action).Message;

    [Fact]
    public void RequestGift_SnapshotsThePlanAndTheBuyersWords_AndIsAnOrdinaryRequestToPay()
    {
        var plan = Plan(12);

        var purchase = Gift(plan);

        Assert.True(purchase.IsGift);
        Assert.Equal(Buyer, purchase.GiftBuyer);
        Assert.Equal("Марія", purchase.GiftRecipientName);
        Assert.Null(purchase.GiftWish);
        Assert.Equal(12, purchase.GiftValidMonths);
        Assert.Equal(160_000, purchase.PriceKopecks);
        Assert.Single(purchase.DomainEvents.OfType<MembershipPurchaseRequested>());
    }

    [Fact]
    public void AnOrdinaryPurchase_IsNotAGift()
    {
        var purchase = MembershipPurchase.Request(Plan(), MembershipClientId.New(), Asked);

        Assert.False(purchase.IsGift);
        Assert.Equal("membership.purchase_not_a_gift", Refusal(() => purchase.IssueGift(GiftCode.New(), Paid, TimeZoneInfo.Utc, Paid)));
    }

    [Fact]
    public void RequestGift_RefusesBeforeAnyMoney_WhatTheIssueWouldRefuse()
    {
        Assert.Equal("membership.plan_not_giftable", Refusal(() => Gift(Plan(null))));
        Assert.Equal("gift.recipient_name_invalid", Refusal(() => Gift(name: "  ")));
        Assert.Equal("gift.recipient_name_invalid", Refusal(() => Gift(name: new string('а', MembershipGift.RecipientNameMaxLength + 1))));
        Assert.Equal("gift.wish_too_long", Refusal(() => Gift(wish: new string('а', MembershipGift.WishMaxLength + 1))));

        var withdrawn = Plan();
        withdrawn.Deactivate();
        Assert.Equal("membership.plan_not_available", Refusal(() => Gift(withdrawn)));
    }

    [Fact]
    public void IssueGift_CompletesThePurchase_FromTheSnapshotNotTheLivePlan()
    {
        var plan = Plan(6);
        var purchase = Gift(plan, wish: "З днем народження");
        plan.SetGiftOffer(null, Asked);
        var code = GiftCode.New();
        purchase.ClearDomainEvents();

        var gift = purchase.IssueGift(code, Paid, TimeZoneInfo.Utc, Paid.AddSeconds(30));

        Assert.Equal(MembershipPurchaseStatus.Completed, purchase.Status);
        Assert.Equal(gift.Id, purchase.GiftId);
        Assert.Null(purchase.MembershipId);
        Assert.Equal(Paid.AddSeconds(30), purchase.CompletedAt);
        Assert.Equal(code, gift.Code);
        Assert.Equal(Space, gift.TenantId);
        Assert.Equal(purchase.Id.Value, gift.PurchaseId);
        Assert.Equal(purchase.PlanId.Value, gift.PlanId);
        Assert.Equal("8 занять", gift.PlanName);
        Assert.Equal(Buyer, gift.Buyer);
        Assert.Equal("З днем народження", gift.Wish);
        Assert.Equal(Paid, gift.IssuedAt);
        Assert.Equal(new DateTimeOffset(Paid.UtcDateTime.Date.AddMonths(6).AddDays(1).AddSeconds(-1), TimeSpan.Zero), gift.ValidUntil);
        Assert.Empty(purchase.DomainEvents);
        Assert.Single(gift.DomainEvents.OfType<MembershipGiftIssued>());
    }

    [Fact]
    public void OneGiftPerPurchase_AndNoneForACancelledOne()
    {
        var purchase = Gift();
        purchase.IssueGift(GiftCode.New(), Paid, TimeZoneInfo.Utc, Paid);
        Assert.Equal("membership.purchase_already_completed", Refusal(() => purchase.IssueGift(GiftCode.New(), Paid, TimeZoneInfo.Utc, Paid)));
        Assert.Equal("membership.purchase_already_completed", Refusal(() => purchase.Cancel("membership_purchase.payment_expired", Paid)));

        var cancelled = Gift();
        cancelled.Cancel("membership_purchase.payment_failed", Paid);
        Assert.Equal("membership.purchase_cancelled", Refusal(() => cancelled.IssueGift(GiftCode.New(), Paid, TimeZoneInfo.Utc, Paid)));

        // «Зарахувати» of the late money reopens it, and then the gift is issued as for any settlement.
        cancelled.ReinstateAfterLateSettlement();
        Assert.Equal(GiftState.Issued, cancelled.IssueGift(GiftCode.New(), Paid, TimeZoneInfo.Utc, Paid).State);
    }

    [Fact]
    public void AGiftPurchase_NeverBecomesAMembershipOfThePayer()
    {
        var purchase = Gift();

        Assert.Equal("membership.purchase_is_gift", Refusal(() => purchase.Complete(MembershipId.New(), Paid)));
        Assert.Equal(MembershipPurchaseStatus.Requested, purchase.Status);
    }
}
