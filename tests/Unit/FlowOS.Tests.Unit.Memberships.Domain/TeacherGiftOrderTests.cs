// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.Events;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Memberships.Domain;

public sealed class TeacherGiftOrderTests
{
    private static readonly DateTimeOffset Now = new(2099, 3, 1, 10, 0, 0, TimeSpan.Zero);

    private static TeacherMembershipPlan Plan(int? giftMonths = 6) => TeacherMembershipPlan.Create(
        new PlatformActorId(Guid.NewGuid()), "Стандарт", 8, false, 60, 140_000, Now, giftValidMonths: giftMonths);

    // #14051 — the buyer's screen names the order before it sends it, so a lost answer does not make a second one.
    [Fact]
    public void AnOrder_KeepsTheIdItWasGiven_AndHasOneOfItsOwnWithout()
    {
        var (plan, buyer) = (Plan(), new PlatformActorId(Guid.NewGuid()));
        var id = TeacherGiftOrderId.New();

        Assert.Equal(id, plan.OrderGift(buyer, "Марія", null, Now, id).Id);
        Assert.NotEqual(default, plan.OrderGift(buyer, "Марія", null, Now).Id);
    }

    [Fact]
    public void OrderGift_SnapshotsThePlanAndWaitsForTheMoney()
    {
        var plan = Plan();
        var buyer = new PlatformActorId(Guid.NewGuid());

        var order = plan.OrderGift(buyer, " Марія ", "Вітаю", Now);
        plan.UpdateDetails("Інший", 4, false, 30, 80_000, plan.Scope, Now);

        Assert.Equal(TeacherGiftOrderStatus.AwaitingPayment, order.Status);
        Assert.Equal(("Стандарт", 8, 140_000L, 6, "Марія"), (order.PlanName, order.VisitCount, order.PriceKopecks, order.ValidMonths, order.RecipientName));
        Assert.Equal(Now.AddDays(TeacherGiftOrder.ConfirmationDays), order.ConfirmBy);
        Assert.IsType<TeacherGiftOrdered>(Assert.Single(order.DomainEvents));
    }

    [Theory]
    [InlineData(null, false, "membership.plan_not_giftable")]
    [InlineData(6, true, "membership.plan_not_offered")]
    public void OrderGift_IsRefusedForAPlanNotOnGiftSale(int? giftMonths, bool retired, string code)
    {
        var plan = Plan(giftMonths);
        if (retired)
            plan.Deactivate();

        var refusal = Assert.Throws<InvalidOperationException>(() => plan.OrderGift(new PlatformActorId(Guid.NewGuid()), "Марія", null, Now));

        Assert.Equal(code, refusal.Message);
    }

    [Fact]
    public void OrderGift_IsRefusedToTheTeacherThemselves()
    {
        var plan = Plan();

        var refusal = Assert.Throws<InvalidOperationException>(() => plan.OrderGift(plan.ActorId, "Марія", null, Now));

        Assert.Equal("membership.sale_to_self", refusal.Message);
    }

    [Fact]
    public void MoveActorOnMerge_FollowsTheBuyer()
    {
        var retired = new PlatformActorId(Guid.NewGuid());
        var survivor = new PlatformActorId(Guid.NewGuid());
        var order = Plan().OrderGift(retired, "Марія", null, Now);

        order.MoveActorOnMerge(retired, survivor);

        Assert.Equal(survivor, order.Buyer);
    }

    private static TeacherGiftOrder Order()
    {
        var order = Plan().OrderGift(new PlatformActorId(Guid.NewGuid()), "Марія", "Вітаю", Now);
        order.ClearDomainEvents();
        return order;
    }

    [Fact]
    public void ConfirmPayment_IssuesOneGiftOnTheOrdersTerms()
    {
        var order = Order();
        var code = GiftCode.New();
        var confirmedAt = Now.AddDays(1);

        var gift = order.ConfirmPayment(TeacherSalePaymentMethod.Transfer, code, confirmedAt, TimeZoneInfo.Utc);

        Assert.Equal((TeacherGiftOrderStatus.Confirmed, TeacherSalePaymentMethod.Transfer, confirmedAt), (order.Status, order.PaidWith, order.ClosedAt));
        Assert.Equal(gift.Id, order.GiftId);
        Assert.Equal((order.Id.Value, order.Buyer, order.ActorId, code, "Стандарт"), (gift.PurchaseId, gift.Buyer, gift.ActorId, gift.Code, gift.PlanName));
        Assert.Equal((order.ActorId, "Марія", "Вітаю"), (gift.ConfirmedBy, gift.RecipientName, gift.Wish));
        // Six months from the day the money was confirmed, to the last second of that day.
        Assert.Equal(confirmedAt.AddMonths(6).Date, gift.ValidUntil.UtcDateTime.Date);
        Assert.Empty(order.DomainEvents);
    }

    [Fact]
    public void ConfirmPayment_IsRefusedOnceTheSevenDaysHavePassed()
    {
        var order = Order();

        var refusal = Assert.Throws<InvalidOperationException>(
            () => order.ConfirmPayment(TeacherSalePaymentMethod.Cash, GiftCode.New(), order.ConfirmBy, TimeZoneInfo.Utc));

        Assert.Equal("membership.gift_order_not_awaiting_payment", refusal.Message);
        Assert.Equal(TeacherGiftOrderStatus.AwaitingPayment, order.Status);
    }

    [Fact]
    public void AClosedOrder_IsNotConfirmedCancelledOrLapsedAgain()
    {
        var order = Order();
        order.Cancel(Now);

        Assert.Equal((TeacherGiftOrderStatus.Cancelled, (DateTimeOffset?)Now), (order.Status, order.ClosedAt));
        Assert.False(Assert.IsType<TeacherGiftOrderClosed>(Assert.Single(order.DomainEvents)).Lapsed);
        foreach (var again in new Action[]
        {
            () => order.ConfirmPayment(TeacherSalePaymentMethod.Cash, GiftCode.New(), Now, TimeZoneInfo.Utc),
            () => order.Cancel(Now),
            () => order.Lapse(order.ConfirmBy),
        })
        {
            Assert.Equal("membership.gift_order_not_awaiting_payment", Assert.Throws<InvalidOperationException>(again).Message);
        }
    }

    [Fact]
    public void CreateMembership_TakesTheOrdersTermsFromTheActivationDay()
    {
        var order = Order();
        order.ConfirmPayment(TeacherSalePaymentMethod.Cash, GiftCode.New(), Now, TimeZoneInfo.Utc);
        var recipient = new PlatformActorId(Guid.NewGuid());
        var day = new DateOnly(2099, 4, 10);

        var membership = order.CreateMembership(recipient, day, Now);

        Assert.Equal((order.ActorId, recipient, 8, order.PlanName), (membership.ActorId, membership.StudentId, membership.RemainingVisits, membership.PlanName));
        Assert.Equal(day, DateOnly.FromDateTime(membership.ValidFrom.UtcDateTime));
        Assert.Equal(day.AddDays(59), DateOnly.FromDateTime(membership.ValidUntil.UtcDateTime));
    }

    [Fact]
    public void CreateMembership_IsRefusedBeforeConfirmationAndToTheTeacher()
    {
        var order = Order();
        var day = new DateOnly(2099, 4, 10);
        Assert.Equal("membership.gift_order_not_confirmed",
            Assert.Throws<InvalidOperationException>(() => order.CreateMembership(new PlatformActorId(Guid.NewGuid()), day, Now)).Message);

        order.ConfirmPayment(TeacherSalePaymentMethod.Cash, GiftCode.New(), Now, TimeZoneInfo.Utc);
        Assert.Equal("membership.sale_to_self", Assert.Throws<InvalidOperationException>(() => order.CreateMembership(order.ActorId, day, Now)).Message);
    }

    [Fact]
    public void Lapse_WaitsForTheSeventhDayAndSaysItLapsed()
    {
        var order = Order();

        var early = Assert.Throws<InvalidOperationException>(() => order.Lapse(order.ConfirmBy.AddSeconds(-1)));
        order.Lapse(order.ConfirmBy);

        Assert.Equal("membership.gift_order_not_due", early.Message);
        Assert.Equal(TeacherGiftOrderStatus.Lapsed, order.Status);
        Assert.True(Assert.IsType<TeacherGiftOrderClosed>(Assert.Single(order.DomainEvents)).Lapsed);
    }
}
