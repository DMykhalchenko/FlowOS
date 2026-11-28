// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Queries;

// #6293 — the Teacher facet's «Оплати» window: the same law as GetTenantPaymentsInWindowQuery, keyed
// by WHO IS OWED rather than which tenant the row happened in. Scoped to hoteling (owner ruling,
// 2026-09-26): OrderOnBookingConfirmedHandler never provisions an Order for a fully venue-less booking
// (DEC-107 — Payments stays tenant-required), so every row this query can ever return still carries a
// real TenantId (the studio), only its Payee differs from that tenant.
public sealed record GetPayeePaymentsInWindowQuery(ConnectionOwner Payee, DateTimeOffset From, DateTimeOffset To);

public sealed class GetPayeePaymentsInWindowQueryHandler
{
    private readonly IPaymentRepository _repository;

    public GetPayeePaymentsInWindowQueryHandler(IPaymentRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<PaymentDto>> HandleAsync(
        GetPayeePaymentsInWindowQuery query, CancellationToken cancellationToken)
    {
        var payments = await _repository
            .GetByPayeeInWindowAsync(query.Payee, query.From, query.To, cancellationToken)
            .ConfigureAwait(false);

        // Same exclusion as GetTenantPaymentsInWindowQueryHandler, for the same reason (#5084): a
        // Refund-kind row is an in-flight attempt, not a payment the teacher would act on.
        var shown = payments
            .Where(p => p.Kind is not SettlementKind.Refund)
            .ToList();

        var dtos = new List<PaymentDto>(shown.Count);
        foreach (var payment in shown)
            dtos.Add(await PaymentDto.FromAsync(payment, _repository, cancellationToken).ConfigureAwait(false));

        return dtos;
    }
}
