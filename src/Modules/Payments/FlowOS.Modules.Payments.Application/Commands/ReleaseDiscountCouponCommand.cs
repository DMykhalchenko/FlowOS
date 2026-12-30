// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

public sealed record ReleaseDiscountCouponCommand(TenantId TenantId, OrderId OrderId);

// #8074 — the order that took the discount was voided with nothing paid, so the discount was never used. An order found reopened by the time
// this runs keeps its coupon: the void this reacts to no longer stands.
public sealed class ReleaseDiscountCouponHandler
{
    private readonly IDiscountCouponRepository _coupons;
    private readonly IOrderRepository _orders;
    private readonly TimeProvider _clock;

    public ReleaseDiscountCouponHandler(IDiscountCouponRepository coupons, IOrderRepository orders, TimeProvider clock)
    {
        _coupons = coupons;
        _orders = orders;
        _clock = clock;
    }

    public async Task HandleAsync(ReleaseDiscountCouponCommand command, CancellationToken cancellationToken)
    {
        var coupon = await _coupons.FindByOrderAsync(command.TenantId, command.OrderId, cancellationToken).ConfigureAwait(false);
        if (coupon is not { IsRedeemed: true })
            return;

        var order = await _orders.FindAsync(command.OrderId, command.TenantId, cancellationToken).ConfigureAwait(false);
        if (order is { IsVoided: false })
            return;

        coupon.Release(command.OrderId, _clock.GetUtcNow());
        try
        {
            await _coupons.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            await _coupons.AbandonUnitOfWorkAsync().ConfigureAwait(false);
            throw;
        }
    }
}
