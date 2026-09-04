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

        // #5084 — a SettlementKind.Refund row is a refund ATTEMPT and is Pending by construction, so it
        // would arrive here as a payment awaiting acceptance. Filtered for the same reason the window
        // query filters it, and stated here too because this query's NAME promises a host-facing pending
        // list: if it is ever wired to one, the bug returns silently.
        //
        // Not the surface #5084 was about, though — checked rather than assumed: this handler's only
        // caller is HostPaymentClient.GetPendingAsync, which nothing in production calls. The «Оплати»
        // cell is fed by GetTenantPaymentsInWindowQuery. A comment in FeedPage.razor still calls this
        // "this group's source", which is how the wrong query got fixed first.
        return payments
            .Where(p => p.Kind is not SettlementKind.Refund)
            .Select(PaymentDto.From)
            .ToList();
    }
}
