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
