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
}
