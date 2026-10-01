// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;

namespace FlowOS.Modules.Payments.Application.Queries;

/// <summary>
/// #3782 — every order that has been OVER-settled: <c>OutstandingKopecks &lt; 0</c>, a credit the studio
/// collected twice (a retried checkout landing alongside the stale attempt it replaced, a reschedule that
/// double-settles, a POS/offline row recorded on top of an online one). <c>Order.OutstandingKopecks</c>
/// already models this state by design (ADR-0017 / DEC-072); nothing surfaced it before this query.
/// </summary>
/// <remarks>
/// Tenant-scoped and unbounded by time, unlike <see cref="GetOutstandingOrdersInWindowQuery"/> — a debt
/// falls out of the feed's window once it is old news, but a credit sitting undetected in the ledger does
/// not become less real for being old, so this read model has no window to age out of.
/// </remarks>
public sealed record GetOverSettledOrdersQuery(TenantId TenantId);

public sealed record OverSettledOrderDto(
    Guid OrderId,
    string SubjectRef,
    Guid ClientId,
    string Description,
    long AmountDueKopecks,
    long SettledKopecks,
    // Negative by construction (that is what "over-settled" means) — the size of the credit is
    // -OutstandingKopecks, not a magnitude field of its own, so a caller cannot forget the sign.
    long OutstandingKopecks,
    DateTimeOffset CreatedAt,
    string? ClientDisplayName,
    // #6748 — the owning studio. Set ONLY by the payee-scoped read (a teacher's list spans studios, so the row
    // has to say whose it is); the tenant-scoped reads leave it null — the studio there is constant.
    Guid? TenantId = null);

public sealed class GetOverSettledOrdersQueryHandler
{
    private readonly IOrderRepository _orders;
    private readonly IPaymentRepository _payments;

    public GetOverSettledOrdersQueryHandler(IOrderRepository orders, IPaymentRepository payments)
    {
        _orders = orders;
        _payments = payments;
    }

    public async Task<IReadOnlyList<OverSettledOrderDto>> HandleAsync(
        GetOverSettledOrdersQuery query, CancellationToken cancellationToken)
    {
        var orders = await _orders.GetByTenantAsync(query.TenantId, cancellationToken).ConfigureAwait(false);

        var overSettled = new List<OverSettledOrderDto>();

        foreach (var order in orders)
        {
            var settlements = await _payments
                .GetByOrderAsync(order.Id, query.TenantId, cancellationToken)
                .ConfigureAwait(false);

            var lines = settlements.Select(SettlementLine.From).ToList();
            var remaining = order.OutstandingKopecks(lines);
            if (remaining >= 0)
                continue;

            var displayName = settlements
                .Select(s => s.ClientDisplayName)
                .FirstOrDefault(n => !string.IsNullOrWhiteSpace(n));

            overSettled.Add(new OverSettledOrderDto(
                order.Id.Value,
                order.CurrentSubjectRef,
                order.ClientId.Value,
                order.Description,
                order.AmountDueKopecks,
                order.AmountDueKopecks - remaining,
                remaining,
                order.CreatedAt,
                displayName));
        }

        return overSettled;
    }
}
