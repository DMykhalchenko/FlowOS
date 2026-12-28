// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Shop.Application.Commands;
using Microsoft.Extensions.DependencyInjection;
using ShopOrderId = FlowOS.Modules.Shop.Domain.ValueObjects.OrderId;

namespace FlowOS.Web.Payments;

public sealed class ShopOrderCheckoutClient : IShopOrderCheckoutClient
{
    // #6488 — a Shop order has no "upcoming" half the way a class occurrence does (it is always placed
    // in the past), so this is look-back only. Sized the same way ClassCheckoutClient's own window is:
    // to keep the list short rather than showing the client's whole order history.
    // Public: the «Магазин» page lists orders over the SAME window, and its «paid» read holds only while the two are equal (#10604).
    private const string CashMethod = "cash";

    public static readonly TimeSpan LookBack = TimeSpan.FromDays(90);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _clock;

    public ShopOrderCheckoutClient(IServiceScopeFactory scopeFactory, TimeProvider clock)
    {
        _scopeFactory = scopeFactory;
        _clock = clock;
    }

    public async Task<IReadOnlyList<CheckoutableShopOrderDto>> GetOutstandingOrdersAsync(
        TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetOutstandingOrdersInWindowQueryHandler>();
        var now = _clock.GetUtcNow();
        var orders = await handler
            .HandleAsync(new GetOutstandingOrdersInWindowQuery(tenantId, now - LookBack, now), cancellationToken)
            .ConfigureAwait(false);

        return orders
            .Where(o => o.ClientId == clientId
                && o.SubjectRef.StartsWith(ShopOrderPaymentOrderId.Prefix, StringComparison.Ordinal))
            .OrderByDescending(o => o.CreatedAt)
            .Select(o => new CheckoutableShopOrderDto(o.SubjectRef, o.Description, o.OutstandingKopecks, o.CreatedAt))
            .ToList();
    }

    public async Task<IReadOnlySet<Guid>> GetPaidOrderIdsAsync(
        TenantId tenantId, IReadOnlyCollection<Guid> shopOrderIds, CancellationToken cancellationToken)
    {
        var paid = new HashSet<Guid>();
        if (shopOrderIds.Count == 0) return paid;

        await using var scope = _scopeFactory.CreateAsyncScope();
        var now = _clock.GetUtcNow();
        var outstanding = await scope.ServiceProvider.GetRequiredService<GetOutstandingOrdersInWindowQueryHandler>()
            .HandleAsync(new GetOutstandingOrdersInWindowQuery(tenantId, now - LookBack, now), cancellationToken)
            .ConfigureAwait(false);
        var owing = new HashSet<string>(
            outstanding.Where(o => o.OutstandingKopecks > 0).Select(o => o.SubjectRef), StringComparer.Ordinal);

        var provisioner = scope.ServiceProvider.GetRequiredService<OrderProvisioner>();
        foreach (var id in shopOrderIds)
        {
            var subjectRef = ShopOrderPaymentOrderId.For(id);
            if (owing.Contains(subjectRef)) continue;
            if (await provisioner.FindAsync(tenantId, subjectRef, cancellationToken).ConfigureAwait(false) is not null)
                paid.Add(id);
        }

        return paid;
    }

    public async Task<ShopOrderSettlement?> GetSettlementAsync(TenantId tenantId, Guid shopOrderId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var order = await sp.GetRequiredService<OrderProvisioner>()
            .FindAsync(tenantId, ShopOrderPaymentOrderId.For(shopOrderId), cancellationToken).ConfigureAwait(false);
        if (order is null) return null;

        var payments = await sp.GetRequiredService<IPaymentRepository>().GetByOrderAsync(order.Id, tenantId, cancellationToken).ConfigureAwait(false);
        // Money that landed, whatever happened to it afterwards (owed back or refunded — that lives in «Оплати»): a provider charge that completed, or cash or a terminal the studio accepted
        // (RecordOfflinePayment: Kind Cash, Accepted, no CompletedAt). An attempt in flight, a comp, a write-off and a refund row took nothing.
        return payments
            .Where(p => p.Kind is SettlementKind.Charge or SettlementKind.Cash
                && p.Status is PaymentStatus.Completed or PaymentStatus.Accepted or PaymentStatus.RefundOwed or PaymentStatus.Refunded
                && (p.CompletedAt ?? p.AcceptedAt) is not null)
            .OrderByDescending(p => p.CompletedAt ?? p.AcceptedAt)
            .Select(p => new ShopOrderSettlement(p.AcceptedMethod, p.Provider?.ToString(), (p.CompletedAt ?? p.AcceptedAt)!.Value))
            .FirstOrDefault();
    }

    public async Task<CollectAndIssueResult> CollectCashAndIssueAsync(TenantId tenantId, Guid shopOrderId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var subjectRef = ShopOrderPaymentOrderId.For(shopOrderId);

        var order = await sp.GetRequiredService<OrderProvisioner>().FindAsync(tenantId, subjectRef, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("shop.order_payment_not_provisioned");

        // Read straight off the order, not through the look-back window: an order older than the window must never read as «nothing owed» and be issued unpaid.
        var settlements = await sp.GetRequiredService<IPaymentRepository>().GetByOrderAsync(order.Id, tenantId, cancellationToken).ConfigureAwait(false);
        var owed = order.OutstandingKopecks(settlements.Select(SettlementLine.From));

        var settled = 0L;
        if (owed > 0)
        {
            try
            {
                await sp.GetRequiredService<RecordOfflinePaymentHandler>().HandleAsync(
                    new RecordOfflinePaymentCommand(tenantId, order.Payee, order.ClientId, subjectRef, owed, order.Description, CashMethod),
                    cancellationToken).ConfigureAwait(false);
                settled = owed;
            }
            catch (InvalidOperationException ex)
            {
                // A concurrent call settled it first: the order is paid, which is all this step is for. Any other code is not ours to name.
                if (ex.Message != DomainErrorCodes.Payment.OrderAlreadyRecorded)
                    throw;
            }
        }

        // #9392 — the desk took the money now; the settlement consumer runs later, and the hand-over cannot wait for it.
        await sp.GetRequiredService<ConfirmOrderHandler>()
            .HandleAsync(new ConfirmOrderCommand(tenantId, new ShopOrderId(shopOrderId)), cancellationToken).ConfigureAwait(false);

        try
        {
            await sp.GetRequiredService<IssueOrderHandler>()
                .HandleAsync(new IssueOrderCommand(tenantId, new ShopOrderId(shopOrderId)), cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex)
        {
            if (ex.Message != "shop.order_already_issued")
                throw;

            return new CollectAndIssueResult(settled, AlreadyIssued: true);
        }

        return new CollectAndIssueResult(settled, AlreadyIssued: false);
    }

    public async Task<ShopCardCharge> StartCardChargeAsync(TenantId tenantId, Guid shopOrderId, string baseUrl, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var subjectRef = ShopOrderPaymentOrderId.For(shopOrderId);

        var order = await sp.GetRequiredService<OrderProvisioner>().FindAsync(tenantId, subjectRef, cancellationToken).ConfigureAwait(false);
        if (order is null)
            return new ShopCardCharge(null, null, "shop.order_payment_not_provisioned");

        var settlements = await sp.GetRequiredService<IPaymentRepository>().GetByOrderAsync(order.Id, tenantId, cancellationToken).ConfigureAwait(false);
        var owed = order.OutstandingKopecks(settlements.Select(SettlementLine.From));
        if (owed <= 0)
            return new ShopCardCharge(null, null, DomainErrorCodes.Payment.OrderAlreadySettled);

        var trimmedBase = baseUrl.TrimEnd('/');
        try
        {
            var started = await sp.GetRequiredService<StartMonobankTerminalChargeHandler>().HandleAsync(
                new StartMonobankTerminalChargeCommand(
                    tenantId, ConnectionOwner.Studio(tenantId), order.ClientId, subjectRef, owed, order.Description,
                    $"{trimmedBase}/payments/mono-terminal/callback", $"{trimmedBase}/payments/mono-terminal/return"),
                cancellationToken).ConfigureAwait(false);
            return new ShopCardCharge(started.PaymentId.Value, started.DeeplinkUrl);
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return new ShopCardCharge(null, null, ex.Message);
        }
    }

    public async Task<string?> GetChargeStatusAsync(TenantId tenantId, Guid paymentId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var payment = await scope.ServiceProvider.GetRequiredService<IPaymentRepository>()
            .FindAsync(new PaymentId(paymentId), tenantId, cancellationToken).ConfigureAwait(false);
        return payment?.Status.ToString();
    }
}
