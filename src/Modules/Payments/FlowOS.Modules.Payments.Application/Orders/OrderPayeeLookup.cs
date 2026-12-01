// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Orders;

// Whom one order's money belongs to, for a path that arrives knowing only the settlement row. D52-X49 (#11727): the terminal that took the money, or sends it back, is that party's.
internal static class OrderPayeeLookup
{
    public static async Task<ConnectionOwner> PayeeOfAsync(this IOrderRepository orders, TenantId tenantId, OrderId orderId, CancellationToken cancellationToken) =>
        (await orders.FindAsync(orderId, tenantId, cancellationToken).ConfigureAwait(false))?.Payee ?? ConnectionOwner.Studio(tenantId);
}
