// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;

namespace FlowOS.Modules.Payments.Application.Queries;

public sealed record GetPendingPaymentsForHostQuery(TenantId TenantId, int Skip = 0, int Take = 50);

public sealed class GetPendingPaymentsForHostQueryHandler
{
    private readonly IPaymentRepository _repository;

    public GetPendingPaymentsForHostQueryHandler(IPaymentRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<PaymentDto>> HandleAsync(GetPendingPaymentsForHostQuery query, CancellationToken cancellationToken)
    {
        var payments = await _repository
            .GetByTenantAsync(query.TenantId, PaymentStatus.Pending, query.Skip, query.Take, cancellationToken)
            .ConfigureAwait(false);

        // #5084 — this is the host's CHARGE group, and `Pending` alone stopped identifying one. A refund
        // attempt is `Pending` by construction (CreateRefundAttempt saves the row before calling the
        // provider), so before this filter every in-flight refund appeared in «Оплати» as a row awaiting
        // acceptance — with an amount, a method chooser and a «Прийняти» key. Accepting one recorded
        // money RECEIVED on the row that exists to send money OUT.
        //
        // Filtered here rather than only refused in the aggregate because the two answer different
        // questions: Payment.Accept decides what is TRUE, this decides what a host is SHOWN. Leaving the
        // row visible and only refusing the click would offer an action that always fails.
        //
        // And it cannot be filtered any later: PaymentDto carries no Kind, so nothing downstream — the
        // feed item, the sheet, the dock key — can tell a refund attempt from a charge. This query is the
        // last place that still knows.
        return payments
            .Where(p => p.Kind is not SettlementKind.Refund)
            .Select(PaymentDto.From)
            .ToList();
    }
}
