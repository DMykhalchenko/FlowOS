// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

// #8074 (DEC-455) — a coupon takes its percent off the next single class of the client it was given to, once, for 90 days.
public sealed class DiscountCouponTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 30, 10, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Studio = TenantId.New();
    private static readonly Guid Client = Guid.NewGuid();

    private readonly InMemoryDiscountCoupons _coupons = new();
    private readonly SeedableOrderRepository _orders = new();
    private readonly Clock _clock = new() { Value = Now };

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Value { get; set; }

        public override DateTimeOffset GetUtcNow() => Value;
    }

    private static string KeyOf(Action act) => Assert.Throws<InvalidOperationException>(act).Message;

    private DiscountCoupon Given(int percent = 10, TenantId? tenant = null, Guid? client = null, DateTimeOffset? at = null)
    {
        var coupon = DiscountCoupon.Issue(tenant ?? Studio, client ?? Client, percent, Guid.NewGuid(), at ?? Now);
        _coupons.Store.Add(coupon);
        return coupon;
    }

    private async Task<Order> BookAsync(string subject, long price = 50_000, DateTimeOffset? payBy = null)
    {
        var order = await new CouponOrderProvisioner(_orders, new OrderProvisioner(_orders), _coupons, _clock).EnsureAsync(
            Studio, Client, PaymentClientId.ForCrmClient(Client), subject, price, "Хатха", null, payBy, CancellationToken.None);
        if (await _orders.FindBySubjectRefAsync(Studio, subject, CancellationToken.None) is null)
            _orders.Seed(order);
        return order;
    }

    [Theory]
    [InlineData(50_000, 10, 45_000)]
    [InlineData(33_333, 15, 28_333)]
    [InlineData(50_000, 100, 0)]
    [InlineData(1, 50, 0)]
    public void PriceFor_TakesThePercentOff_ToTheKopeck(long list, int percent, long due) =>
        Assert.Equal(due, DiscountCoupon.Issue(Studio, Client, percent, Guid.NewGuid(), Now).PriceFor(list));

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public void Issue_RefusesAPercentOutsideTheRange(int percent) =>
        Assert.Equal("payment.coupon_percent_invalid", KeyOf(() => DiscountCoupon.Issue(Studio, Client, percent, Guid.NewGuid(), Now)));

    [Fact]
    public void Redeem_IsRefusedTheSecondTime_AndAfterTheExpiry()
    {
        var used = Given();
        used.Redeem(OrderId.New(), Now);
        Assert.Equal("payment.coupon_already_used", KeyOf(() => used.Redeem(OrderId.New(), Now)));

        var old = Given();
        Assert.True(old.IsUsable(Now.AddDays(90).AddTicks(-1)));
        Assert.False(old.IsUsable(Now.AddDays(90)));
        Assert.Equal("payment.coupon_expired", KeyOf(() => old.Redeem(OrderId.New(), Now.AddDays(90))));
    }

    [Fact]
    public async Task Issue_IsOncePerGrant()
    {
        var command = new IssueDiscountCouponCommand(Studio, Client, 15, Guid.NewGuid());
        var handler = new IssueDiscountCouponHandler(_coupons, _clock);

        Assert.True(await handler.HandleAsync(command, CancellationToken.None));
        Assert.False(await handler.HandleAsync(command, CancellationToken.None));

        var coupon = Assert.Single(_coupons.Store);
        Assert.Equal((15, Client, Studio, Now.AddDays(90)), (coupon.Percent, coupon.ClientId, coupon.TenantId, coupon.ExpiresAt));
    }

    [Fact]
    public async Task AFailedSave_LeavesNothingTracked_ForTheNextMessageOfTheBatch()
    {
        Given();
        var order = await BookAsync("booking-1");
        order.Void([], "booking.cancelled", Now);
        _coupons.FailsToSave = true;

        await Assert.ThrowsAsync<InvalidOperationException>(() => new IssueDiscountCouponHandler(_coupons, _clock)
            .HandleAsync(new IssueDiscountCouponCommand(Studio, Client, 15, Guid.NewGuid()), CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => new ReleaseDiscountCouponHandler(_coupons, _orders, _clock)
            .HandleAsync(new ReleaseDiscountCouponCommand(Studio, order.Id), CancellationToken.None));

        Assert.Equal(2, _coupons.Abandoned);
    }

    [Fact]
    public async Task TheNextClass_TakesTheCoupon_AndTheOneAfterPaysInFull()
    {
        var coupon = Given();

        var first = await BookAsync("booking-1");
        var second = await BookAsync("booking-2");

        Assert.Equal((45_000, 50_000), (first.AmountDueKopecks, second.AmountDueKopecks));
        Assert.Equal(first.Id, coupon.OrderId);
    }

    [Fact]
    public async Task ARedeliveredBooking_KeepsItsOrder_AndTakesNoSecondCoupon()
    {
        Given();
        var spare = Given(percent: 50);

        var first = await BookAsync("booking-1");
        var again = await BookAsync("booking-1");

        Assert.Same(first, again);
        Assert.False(spare.IsRedeemed);
    }

    [Fact]
    public async Task ACouponOfAnotherStudio_OfAnotherClient_OrExpired_IsNotTaken()
    {
        Given(tenant: TenantId.New());
        Given(client: Guid.NewGuid());
        Given(at: Now.AddDays(-90));

        Assert.Equal(50_000, (await BookAsync("booking-1")).AmountDueKopecks);
        Assert.All(_coupons.Store, c => Assert.False(c.IsRedeemed));
    }

    [Fact]
    public async Task TheCouponThatExpiresFirst_IsTakenFirst()
    {
        Given(percent: 50);
        Given(percent: 10, at: Now.AddDays(-30));

        Assert.Equal(45_000, (await BookAsync("booking-1")).AmountDueKopecks);
    }

    [Fact]
    public async Task AWholeDiscount_LeavesNothingOwed_AndNoDeadline()
    {
        Given(percent: 100);

        var order = await BookAsync("booking-1", payBy: Now.AddDays(1));

        Assert.Equal(0, order.AmountDueKopecks);
        Assert.Null(order.PayByUtc);
    }

    [Fact]
    public async Task AVoidedOrder_GivesTheCouponBack_WithTheExpiryItHad_AndALiveOneDoesNot()
    {
        var coupon = Given();
        var order = await BookAsync("booking-1");
        var release = new ReleaseDiscountCouponHandler(_coupons, _orders, _clock);

        await release.HandleAsync(new ReleaseDiscountCouponCommand(Studio, order.Id), CancellationToken.None);
        Assert.True(coupon.IsRedeemed);

        order.Void([], "booking.cancelled", Now);
        await release.HandleAsync(new ReleaseDiscountCouponCommand(Studio, order.Id), CancellationToken.None);
        Assert.True(coupon.IsUsable(Now));
        Assert.Equal(Now.AddDays(90), coupon.ExpiresAt);

        Assert.Equal(45_000, (await BookAsync("booking-2")).AmountDueKopecks);

        // A redelivery of the first void must not free the coupon the second order holds.
        await release.HandleAsync(new ReleaseDiscountCouponCommand(Studio, order.Id), CancellationToken.None);
        Assert.True(coupon.IsRedeemed);
    }

    [Fact]
    public void AReopenedOrder_TakesItsCouponAgain_UnlessAnotherOrderHasIt()
    {
        var order = OrderId.New();
        var other = OrderId.New();
        var coupon = Given();
        coupon.Redeem(order, Now);
        coupon.Release(order, Now);

        coupon.Reclaim(order);
        Assert.True(coupon.IsRedeemed);

        coupon.Release(order, Now);
        coupon.Redeem(other, Now);
        coupon.Reclaim(order);
        Assert.Equal(other, coupon.OrderId);
    }

    [Fact]
    public async Task AMovedBooking_KeepsThePercent_OfTheNewPrice()
    {
        Given();
        var order = await BookAsync("booking-1");

        await new RepointOrderSubjectHandler(_orders, new SeedablePaymentRepository(), _coupons)
            .HandleAsync(new RepointOrderSubjectCommand(Studio, "booking-1", "booking-2", 60_000, "Віньяса"), CancellationToken.None);

        Assert.Equal(54_000, order.AmountDueKopecks);
    }
}
