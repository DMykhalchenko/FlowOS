// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Queries;

/// <summary>
/// #3478 — what the studio is OWED inside the «Оплати» window, as opposed to what it received.
/// </summary>
/// <remarks>
/// Outstanding-ness is <b>derived</b>, never stored (ADR-0017 / DEC-072: paid-state comes from the
/// order's balance). So this cannot be a WHERE clause on the orders table: the orders in the window are
/// read whole, their settlement rows fetched, and the balance computed by the aggregate's own
/// <c>OutstandingKopecks</c> — the same member the pay key asks. Asking a different question here is how
/// a money view and a pay key come to disagree.
/// </remarks>
public sealed record GetOutstandingOrdersInWindowQuery(TenantId TenantId, DateTimeOffset From, DateTimeOffset To);

public sealed record OutstandingOrderDto(
    Guid OrderId,
    string SubjectRef,
    Guid ClientId,
    string Description,
    long AmountDueKopecks,
    long SettledKopecks,
    long OutstandingKopecks,
    DateTimeOffset CreatedAt,
    string? ClientDisplayName,
    // #3638 — a settlement attempt is already running against this order (a Pending charge or cash row).
    // The balance is genuinely outstanding, so the order still belongs to this result: an attempt in
    // flight is not a payment. What it changes is what a SURFACE may offer on it, which is the surface's
    // decision and not this query's — so the fact is reported, not acted on here.
    bool HasSettlementInFlight,
    // #5797 — WHICH identity space ClientId names, so a caller that wants to backfill a null
    // ClientDisplayName (Web layer only — Payments must not resolve a CRM name itself) knows whether
    // there is a CRM client to resolve it from at all.
    PaymentClientKind ClientKind,
    // #6748 — the owning studio. Set ONLY by the payee-scoped read (a teacher's list spans studios, so the row
    // has to say whose it is); the tenant-scoped reads leave it null — the studio there is constant.
    Guid? TenantId = null,
    // #9386 — whether a reminder can be asked for this order at all (Order.ReminderRefusal is null). False for a debt whose booking lapsed or whose attempt expired: the host can still
    // take the money or cancel it, but «Нагадати» would be refused, so the list does not offer it and does not ask for a move.
    bool Remindable = true);

public sealed class GetOutstandingOrdersInWindowQueryHandler
{
    private readonly IOrderRepository _orders;
    private readonly IPaymentRepository _payments;

    public GetOutstandingOrdersInWindowQueryHandler(IOrderRepository orders, IPaymentRepository payments)
    {
        _orders = orders;
        _payments = payments;
    }

    public async Task<IReadOnlyList<OutstandingOrderDto>> HandleAsync(
        GetOutstandingOrdersInWindowQuery query, CancellationToken cancellationToken)
    {
        var orders = await _orders
            .GetByTenantInWindowAsync(query.TenantId, query.From, query.To, cancellationToken)
            .ConfigureAwait(false);

        var outstanding = new List<OutstandingOrderDto>();

        foreach (var order in orders)
        {
            // #9386 — the host took this debt off its list with «Прибрати»: the order still owes the money, the list stops asking.
            if (order.HostHiddenAt is not null)
                continue;

            var settlements = await _payments
                .GetByOrderAsync(order.Id, query.TenantId, cancellationToken)
                .ConfigureAwait(false);

            var lines = settlements.Select(SettlementLine.From).ToList();
            var remaining = order.OutstandingKopecks(lines);
            if (remaining <= 0)
                continue;

            // The display name is usually carried on a settlement row rather than the order, because most
            // orders are provisioned by a payment-initiating command. But an order provisioned straight from
            // a booking confirmation (#3478/#5739) can have no settlement row at all — nobody has attempted
            // to pay yet — so the order's own ClientDisplayName (set at #5739) is the fallback, not a second
            // "no name" case.
            var displayName = settlements
                .Select(s => s.ClientDisplayName)
                .Append(order.ClientDisplayName)
                .FirstOrDefault(n => !string.IsNullOrWhiteSpace(n));

            // A Refund or CreditOwed row in flight is not an attempt to SETTLE this order — it documents
            // money going the other way — so only the settling kinds count as an attempt.
            var inFlight = settlements.Any(s =>
                s.Status is PaymentStatus.Pending
                && s.Kind is SettlementKind.Charge or SettlementKind.Cash
                          or SettlementKind.Comp or SettlementKind.WriteOff);

            outstanding.Add(new OutstandingOrderDto(
                order.Id.Value,
                order.CurrentSubjectRef,
                order.ClientId.Value,
                order.Description,
                order.AmountDueKopecks,
                order.AmountDueKopecks - remaining,
                remaining,
                order.CreatedAt,
                displayName,
                inFlight,
                order.ClientId.Kind,
                Remindable: order.ReminderRefusal(lines) is null));
        }

        return outstanding;
    }
}
