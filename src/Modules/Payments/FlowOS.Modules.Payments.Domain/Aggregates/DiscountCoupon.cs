// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Domain.Aggregates;

// #8074 (DEC-455) — a percent off one single class, given to a studio's client by the studio's own reward rule. It is spent by the order that
// takes the discount, not by the payment of it: the order fixes what is owed (ADR-0017), so the price a person sees is the price they pay.
// The holder is the CRM client, not a payer id: a payer changes from the client to an account the day the client links one.
public sealed class DiscountCoupon : ITenantOwned
{
    public static readonly TimeSpan Validity = TimeSpan.FromDays(90);

    public DiscountCouponId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public Guid ClientId { get; private set; }
    public int Percent { get; private set; }

    // The reward grant it fulfils: one coupon per grant, so a redelivered grant makes no second one.
    public Guid SourceGrantId { get; private set; }
    public DateTimeOffset IssuedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public OrderId? OrderId { get; private set; }

    // Set when the order that took it was voided: the coupon is free again, and OrderId still says which order that was.
    public DateTimeOffset? ReleasedAt { get; private set; }

    public bool IsRedeemed => OrderId is not null && ReleasedAt is null;

    // Required by EF Core for materialization.
    private DiscountCoupon() { }

    public static DiscountCoupon Issue(TenantId tenantId, Guid clientId, int percent, Guid sourceGrantId, DateTimeOffset now)
    {
        if (clientId == Guid.Empty)
            throw new InvalidOperationException("payment.client_id_required");
        if (percent is < 1 or > 100)
            throw new InvalidOperationException("payment.coupon_percent_invalid");

        return new DiscountCoupon
        {
            Id = DiscountCouponId.New(),
            TenantId = tenantId,
            ClientId = clientId,
            Percent = percent,
            SourceGrantId = sourceGrantId,
            IssuedAt = now,
            ExpiresAt = now.Add(Validity),
        };
    }

    public bool IsUsable(DateTimeOffset now) => !IsRedeemed && now < ExpiresAt;

    public long PriceFor(long listPriceKopecks) =>
        listPriceKopecks - (long)Math.Round(listPriceKopecks * Percent / 100m, MidpointRounding.AwayFromZero);

    public void Redeem(OrderId orderId, DateTimeOffset now)
    {
        if (IsRedeemed)
            throw new InvalidOperationException("payment.coupon_already_used");
        if (now >= ExpiresAt)
            throw new InvalidOperationException("payment.coupon_expired");

        OrderId = orderId;
        ReleasedAt = null;
    }

    // The order that took the discount was voided. Idempotent, and deaf to an order that is not the one holding it.
    public void Release(OrderId orderId, DateTimeOffset now)
    {
        if (IsRedeemed && OrderId == orderId)
            ReleasedAt = now;
    }

    // The voided order was reopened at its discounted price (a late payment was credited): a coupon not spent elsewhere since is spent on it again.
    public void Reclaim(OrderId orderId)
    {
        if (OrderId == orderId)
            ReleasedAt = null;
    }

    public void MoveToClient(Guid survivorClientId) => ClientId = survivorClientId;
}
