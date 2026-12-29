// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Shop.Application.Commands;
using FlowOS.Modules.Shop.Domain.Aggregates;
using FlowOS.Web.Presentation;
using Microsoft.Extensions.DependencyInjection;
using IShopOrderRepository = FlowOS.Modules.Shop.Application.Queries.IOrderRepository;
using ShopClientId = FlowOS.Modules.Shop.Domain.ValueObjects.ShopClientId;
using ShopOrder = FlowOS.Modules.Shop.Domain.Aggregates.Order;
using ShopOrderId = FlowOS.Modules.Shop.Domain.ValueObjects.OrderId;

namespace FlowOS.Web.Payments;

// ADR-0014 — every operation resolves from its own child scope.
public sealed class StudentShopOrderClient(IServiceScopeFactory scopeFactory) : IStudentShopOrderClient
{
    public async Task<IReadOnlyList<StudentShopOrderDto>> GetWaitingAsync(PlatformActorId person, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var clients = await sp.GetRequiredService<IClientRepository>()
            .GetByLinkedActorAcrossTenantsAsync(person, cancellationToken).ConfigureAwait(false);

        var waiting = new List<(ShopOrder Order, StudentShopOrderDto Row)>();
        foreach (var client in clients)
        {
            var orders = await sp.GetRequiredService<IShopOrderRepository>()
                .GetByClientAsync(client.TenantId, new ShopClientId(client.Id.Value), cancellationToken).ConfigureAwait(false);
            foreach (var order in orders.Where(o => o.Status == OrderStatus.Pending))
            {
                var (due, paid) = await DueAsync(sp, order, cancellationToken).ConfigureAwait(false);
                if (due <= 0)
                    continue;

                var space = await sp.GetRequiredService<ITenantRepository>().FindAsync(order.TenantId, cancellationToken).ConfigureAwait(false);
                waiting.Add((order, new StudentShopOrderDto(
                    order.Id.Value, order.TenantId.Value, What(order), space?.Name ?? string.Empty, due,
                    order.PlacedAt + ShopOrder.PaymentWindow, await CanPayOnlineAsync(sp, order.TenantId, cancellationToken).ConfigureAwait(false), paid)));
            }
        }

        return [.. waiting.OrderBy(w => w.Order.PlacedAt).ThenBy(w => w.Row.OrderId).Select(w => w.Row)];
    }

    public async Task<StudentShopCheckout> PayAsync(PlatformActorId person, Guid tenantId, Guid orderId, string baseUrl, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var tenant = new TenantId(tenantId);
        if (await OwnWaitingAsync(sp, person, tenant, orderId, cancellationToken).ConfigureAwait(false) is not { } own)
            return new(null, "shop.order_not_found");

        var orderRef = ShopOrderPaymentOrderId.For(orderId);
        var trimmed = baseUrl.TrimEnd('/');
        var liqPayCallbackUrl = $"{trimmed}/payments/callback?tenantId={tenantId}";
        var returnUrl = $"{trimmed}/me/payments";

        var existing = await sp.GetRequiredService<GetPaymentStatusByOrderIdQueryHandler>()
            .HandleAsync(new GetPaymentStatusByOrderIdQuery(tenant, orderRef), cancellationToken).ConfigureAwait(false);

        // A second tap gets the live attempt back, never a second charge.
        if (existing.OutstandingKopecks is not null)
        {
            switch (await CheckoutResumption.TryResumeAsync(sp, tenant, orderRef, existing, liqPayCallbackUrl, returnUrl, cancellationToken).ConfigureAwait(false))
            {
                case CheckoutResumption.Outcome.Resumed resumed:
                    return new(resumed.Checkout, null);
                case CheckoutResumption.Outcome.StillLive:
                    return new(null, "payment.checkout_still_open");
                case CheckoutResumption.Outcome.Proceed proceed:
                    existing = proceed.Status;
                    break;
            }

            if (!existing.CanOpenCheckout)
                return new(null, "payment.order_already_settled");
        }

        var amount = existing.OutstandingKopecks ?? own.TotalKopecks;
        try
        {
            var checkout = await sp.GetRequiredService<GenerateOnlineCheckoutHandler>().HandleAsync(
                new GenerateOnlineCheckoutCommand(
                    tenant, ConnectionOwner.Studio(tenant), PaymentClientId.ForCrmClient(own.ClientId.Value), orderRef, amount, What(own),
                    liqPayCallbackUrl, $"{trimmed}/payments/mono/callback", returnUrl),
                cancellationToken).ConfigureAwait(false);
            return new(checkout, null);
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return new(null, ex.Message);
        }
    }

    public async Task<string?> CancelAsync(PlatformActorId person, Guid tenantId, Guid orderId, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var tenant = new TenantId(tenantId);
        if (await OwnWaitingAsync(sp, person, tenant, orderId, cancellationToken).ConfigureAwait(false) is null)
            return "shop.order_not_cancellable";

        // Money already landed: the order is paid, and cancelling a paid order is the space's move.
        if (await ShopOrderPaidConfirmation.ConfirmIfPaidAsync(sp, tenant, orderId, cancellationToken).ConfigureAwait(false))
            return "shop.order_not_cancellable";

        try
        {
            await sp.GetRequiredService<CancelOrderHandler>()
                .HandleAsync(new CancelOrderCommand(tenant, new ShopOrderId(orderId)), cancellationToken).ConfigureAwait(false);
            return null;
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return ex.Message;
        }
    }

    // Only the buyer's own order, and only while it waits: the ids arrive from the browser.
    private static async Task<ShopOrder?> OwnWaitingAsync(
        IServiceProvider sp, PlatformActorId person, TenantId tenantId, Guid orderId, CancellationToken cancellationToken)
    {
        var order = await sp.GetRequiredService<IShopOrderRepository>().FindAsync(new ShopOrderId(orderId), tenantId, cancellationToken).ConfigureAwait(false);
        if (order is not { Status: OrderStatus.Pending })
            return null;

        var client = await sp.GetRequiredService<IClientRepository>().FindByLinkedActorAsync(tenantId, person, cancellationToken).ConfigureAwait(false);
        return client is not null && client.Id.Value == order.ClientId.Value ? order : null;
    }

    // What Payments still waits for; the order's total while its payments order is not provisioned yet.
    private static async Task<(long Due, long Paid)> DueAsync(IServiceProvider sp, ShopOrder order, CancellationToken cancellationToken)
    {
        var payments = await sp.GetRequiredService<OrderProvisioner>()
            .FindAsync(order.TenantId, ShopOrderPaymentOrderId.For(order.Id.Value), cancellationToken).ConfigureAwait(false);
        if (payments is null)
            return (order.TotalKopecks, 0);

        var settlements = await sp.GetRequiredService<IPaymentRepository>().GetByOrderAsync(payments.Id, order.TenantId, cancellationToken).ConfigureAwait(false);
        var due = payments.OutstandingKopecks(settlements.Select(SettlementLine.From));
        return (due, Math.Max(0, payments.AmountDueKopecks - due));
    }

    private static async Task<bool> CanPayOnlineAsync(IServiceProvider sp, TenantId tenantId, CancellationToken cancellationToken)
    {
        var providers = await sp.GetRequiredService<GenerateOnlineCheckoutHandler>()
            .ConnectedOnlineProvidersAsync(ConnectionOwner.Studio(tenantId), cancellationToken).ConfigureAwait(false);
        return providers.Count > 0
            && !await sp.GetRequiredService<IPaymentProviderConnectionsClient>()
                .IsOnlineLimitReachedAsync(PaymentsSubject.Studio(tenantId.Value), cancellationToken).ConfigureAwait(false);
    }

    private static string What(ShopOrder order) => order.LineItems.Count switch
    {
        0 => string.Empty,
        1 => order.LineItems[0].Quantity > 1 ? $"{order.LineItems[0].ProductName} ×{order.LineItems[0].Quantity}" : order.LineItems[0].ProductName,
        var n => $"{order.LineItems[0].ProductName} +{n - 1}",
    };
}
