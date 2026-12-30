// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Gamification.Domain.Events;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Payments;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #8074 (DEC-455) — both payloads are the REAL events serialised, so a renamed field fails here and not in the live drain.
public sealed class DiscountCouponOutboxHandlersTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 30, 10, 0, 0, TimeSpan.Zero);
    private readonly TenantId _tenant = TenantId.New();
    private readonly Guid _client = Guid.NewGuid();
    private readonly IDiscountCouponRepository _coupons = Substitute.For<IDiscountCouponRepository>();

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private OutboxMessage MessageOf<T>(T raised) => OutboxMessage.For(_tenant, typeof(T).FullName!, JsonSerializer.Serialize(raised), Now);

    [Fact]
    public async Task ADiscountGrant_MakesTheClientsCoupon_AndARedeliveryMakesNone()
    {
        var grant = RewardGrantId.New();
        var message = MessageOf(new RuleDiscountGranted(_tenant, grant, GamificationSubject.OfClient(_client), RewardRuleId.New(), 15, Now));
        var handler = new DiscountCouponOnRewardRuleGrantedHandler(new IssueDiscountCouponHandler(_coupons, new FixedClock()));
        Assert.Equal(message.EventType, handler.EventType);

        await handler.HandleAsync(message, CancellationToken.None);
        _coupons.ExistsForGrantAsync(_tenant, grant.Value, Arg.Any<CancellationToken>()).Returns(true);
        await handler.HandleAsync(message, CancellationToken.None);

        await _coupons.Received(1).AddAsync(
            Arg.Is<DiscountCoupon>(c => c.TenantId == _tenant && c.ClientId == _client && c.Percent == 15 && c.SourceGrantId == grant.Value),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AVoidedOrder_FreesTheCouponItTook()
    {
        var order = OrderId.New();
        var coupon = DiscountCoupon.Issue(_tenant, _client, 15, Guid.NewGuid(), Now);
        coupon.Redeem(order, Now);
        _coupons.FindByOrderAsync(_tenant, order, Arg.Any<CancellationToken>()).Returns(coupon);
        var handler = new DiscountCouponOnOrderVoidedHandler(
            new ReleaseDiscountCouponHandler(_coupons, Substitute.For<IOrderRepository>(), new FixedClock()));
        var message = MessageOf(new OrderVoided(_tenant, order, "booking.cancelled", Now));
        Assert.Equal(message.EventType, handler.EventType);

        await handler.HandleAsync(message, CancellationToken.None);

        Assert.True(coupon.IsUsable(Now));
    }

    [Fact]
    public async Task AnUnreadablePayload_Throws_SoTheOutboxRetriesIt()
    {
        var issue = new DiscountCouponOnRewardRuleGrantedHandler(new IssueDiscountCouponHandler(_coupons, new FixedClock()));
        var release = new DiscountCouponOnOrderVoidedHandler(
            new ReleaseDiscountCouponHandler(_coupons, Substitute.For<IOrderRepository>(), new FixedClock()));

        await Assert.ThrowsAsync<InvalidOperationException>(() => issue.HandleAsync(OutboxMessage.For(_tenant, issue.EventType, "{}", Now), CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => release.HandleAsync(OutboxMessage.For(_tenant, release.EventType, "{}", Now), CancellationToken.None));
    }
}
