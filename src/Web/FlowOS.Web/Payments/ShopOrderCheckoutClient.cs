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

/// <summary>
/// #6488 — the checkout page's optional Shop-order picker: a client's own placed-but-unsettled Shop
/// orders, so the operator can bind a checkout to one instead of only a bare client + free amount.
/// Composed entirely from the existing <see cref="GetOutstandingOrdersInWindowQueryHandler"/> (ADR-0014:
/// resolves it from a fresh <see cref="IServiceScopeFactory"/> child scope rather than constructor-
/// injecting it, the same shape <c>HostPaymentClient.GetOutstandingInWindowAsync</c> already uses) — no
/// new Application-layer query.
/// </summary>
public interface IShopOrderCheckoutClient
{
    Task<IReadOnlyList<CheckoutableShopOrderDto>> GetOutstandingOrdersAsync(
        TenantId tenantId, Guid clientId, CancellationToken cancellationToken);

    // Which of these shop orders are PAID — positively found: a Payments order exists for it and nothing is outstanding on it. «Not unpaid» is not «paid»: an order whose
    // Payments order is not provisioned yet (the outbox has not delivered OrderPlaced) or is outside the look-back is UNKNOWN, and unknown is not in the result. The «Магазин» page
    // shows the key «Видати» only for a paid one — a key on an unknown order would hand goods over for nothing.
    Task<IReadOnlySet<Guid>> GetPaidOrderIdsAsync(TenantId tenantId, IReadOnlyCollection<Guid> shopOrderIds, CancellationToken cancellationToken);

    // #7514 / DEC-287 item 3 — «Отримати N ₴ і видати»: the settlement in Payments first, then the issue in Shop. Idempotent: what is already paid is not
    // settled again and an order already issued is not an error. A failed issue leaves the settlement in «Оплати» and the order «до видачі»; the exception is rethrown.
    Task<CollectAndIssueResult> CollectCashAndIssueAsync(TenantId tenantId, Guid shopOrderId, CancellationToken cancellationToken);

    // #10601 — «Картка · Tap to Phone»: starts a monobank terminal attempt for what the order still owes and returns the link that opens «Термінал by mono» on the OPERATOR'S phone. Nothing is issued here:
    // the page polls the payment and hands the order over only when it is Completed. A refusal comes back as a code (never thrown), the same shape the class desk charge answers in.
    Task<ShopCardCharge> StartCardChargeAsync(TenantId tenantId, Guid shopOrderId, string baseUrl, CancellationToken cancellationToken);

    // The attempt's own status — null when the payment is not found for this tenant; the caller's poll treats null as «stop».
    Task<string?> GetChargeStatusAsync(TenantId tenantId, Guid paymentId, CancellationToken cancellationToken);

    // #10828 layer 4 — how and when a shop order was paid, for the record of a closed order (boards ShopOrderIssued, ShopOrderCancelled: «Оплата · картка · сьогодні, 10:04»).
    // The newest charge that took the money, whatever happened to it after (a cancelled order's payment may be refund-owed or refunded). Null when nothing took money.
    Task<ShopOrderSettlement?> GetSettlementAsync(TenantId tenantId, Guid shopOrderId, CancellationToken cancellationToken);
}

// Method is the stored code or the rail (PaymentRecordFormatter), null when neither is one the UI names.
public sealed record ShopOrderSettlement(string? AcceptedMethod, string? Provider, DateTimeOffset At);

// DeeplinkUrl is null exactly when ErrorCode is set; PaymentId is the attempt the page watches.
public sealed record ShopCardCharge(Guid? PaymentId, string? DeeplinkUrl, string? ErrorCode = null);

// SettledKopecks is what THIS call took (0 when the order was already paid); AlreadyIssued is true when another call issued it first.
public sealed record CollectAndIssueResult(long SettledKopecks, bool AlreadyIssued);

public sealed record CheckoutableShopOrderDto(
    string SubjectRef, string Description, long OutstandingKopecks, DateTimeOffset CreatedAt);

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
