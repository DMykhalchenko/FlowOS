// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Shop.Application.Commands;
using Microsoft.Extensions.DependencyInjection;
using ShopOrderId = FlowOS.Modules.Shop.Domain.ValueObjects.OrderId;

namespace FlowOS.Web.Payments;

// #9392 — a shop order is confirmed by the settlement consumer, which runs after the money landed. Whoever cannot wait for it (the hand-over at
// the desk, the lapse sweep) asks Payments here and confirms in its own scope.
internal static class ShopOrderPaidConfirmation
{
    /// <summary>True when any money stands on the order, paid in full or in part.</summary>
    public static async Task<bool> HoldsMoneyAsync(IServiceProvider services, TenantId tenantId, Guid shopOrderId, CancellationToken cancellationToken)
    {
        var order = await services.GetRequiredService<OrderProvisioner>()
            .FindAsync(tenantId, ShopOrderPaymentOrderId.For(shopOrderId), cancellationToken).ConfigureAwait(false);
        if (order is null || order.IsVoided)
            return false;

        var payments = await services.GetRequiredService<IPaymentRepository>().GetByOrderAsync(order.Id, tenantId, cancellationToken).ConfigureAwait(false);
        return order.OutstandingKopecks(payments.Select(SettlementLine.From)) < order.AmountDueKopecks;
    }

    /// <returns>True when Payments holds the order as owing nothing (and it is now confirmed).</returns>
    public static async Task<bool> ConfirmIfPaidAsync(IServiceProvider services, TenantId tenantId, Guid shopOrderId, CancellationToken cancellationToken)
    {
        var order = await services.GetRequiredService<OrderProvisioner>()
            .FindAsync(tenantId, ShopOrderPaymentOrderId.For(shopOrderId), cancellationToken).ConfigureAwait(false);
        if (order is null || order.IsVoided)
            return false;

        var payments = await services.GetRequiredService<IPaymentRepository>().GetByOrderAsync(order.Id, tenantId, cancellationToken).ConfigureAwait(false);
        if (order.OutstandingKopecks(payments.Select(SettlementLine.From)) > 0)
            return false;

        await services.GetRequiredService<ConfirmOrderHandler>()
            .HandleAsync(new ConfirmOrderCommand(tenantId, new ShopOrderId(shopOrderId)), cancellationToken).ConfigureAwait(false);
        return true;
    }
}
