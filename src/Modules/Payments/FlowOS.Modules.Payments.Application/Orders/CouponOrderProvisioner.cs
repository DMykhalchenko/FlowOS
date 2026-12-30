// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Orders;

// #8074 (DEC-455) — the order of a single class of a studio, less the client's coupon when they hold one. Only a NEW order takes a coupon: an
// existing one stands at the amount it was created with, so the subject is locked before looking. Does not save, like OrderProvisioner.
public sealed class CouponOrderProvisioner
{
    private readonly IOrderRepository _orders;
    private readonly OrderProvisioner _provisioner;
    private readonly IDiscountCouponRepository _coupons;
    private readonly TimeProvider _clock;

    public CouponOrderProvisioner(IOrderRepository orders, OrderProvisioner provisioner, IDiscountCouponRepository coupons, TimeProvider clock)
    {
        _orders = orders;
        _provisioner = provisioner;
        _coupons = coupons;
        _clock = clock;
    }

    public async Task<Order> EnsureAsync(
        TenantId tenantId, Guid crmClientId, PaymentClientId payer, string subjectRef, long listPriceKopecks, string description,
        string? clientDisplayName, DateTimeOffset? payByUtc, CancellationToken cancellationToken)
    {
        await _orders.LockSubjectAsync(tenantId, subjectRef, cancellationToken).ConfigureAwait(false);

        var existing = await _provisioner.FindAsync(tenantId, subjectRef, cancellationToken).ConfigureAwait(false);
        if (existing is not null)
            return existing;

        var now = _clock.GetUtcNow();
        var coupon = await _coupons.FindUsableAsync(tenantId, crmClientId, now, cancellationToken).ConfigureAwait(false);
        var due = coupon?.PriceFor(listPriceKopecks) ?? listPriceKopecks;

        var order = await _provisioner.EnsureAsync(
            tenantId, ConnectionOwner.Studio(tenantId), payer, subjectRef, due, description, cancellationToken,
            clientDisplayName, due > 0 ? payByUtc : null).ConfigureAwait(false);
        coupon?.Redeem(order.Id, now);
        return order;
    }
}
