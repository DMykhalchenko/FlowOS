// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Payments.Application.Queries;

// The number on the «Оплати» ring cell (#5942, owner ruling 2026-09-20): settlement rows that still ask
// a human for something — `Pending` (an attempt in flight, the operator's Accept) and `RefundOwed`
// (money owed back that a human settles by hand, DEC-069). Settled rows — Completed, Accepted, Failed,
// Refunded, Expired, RefundFailed — are the history half below «зараз» and are not counted: counting
// them would put the tenant's whole ledger on the badge, a digit that only grows.
//
// It is a COUNT, deliberately not the cell's own read: selecting «Оплати» runs four merged queries
// (payments, debts, rent charges, credits) plus their name resolution, and the ring must trigger none
// of them. The three NON-payment kinds are therefore outside this number today — see the ring spec;
// counting a debt means deriving a balance per order, which is not a COUNT(*) and needs its own ruling.
public sealed record GetPendingPaymentCountQuery(TenantId TenantId);

public sealed class GetPendingPaymentCountQueryHandler
{
    private readonly IPaymentRepository _repository;

    public GetPendingPaymentCountQueryHandler(IPaymentRepository repository) => _repository = repository;

    public Task<int> HandleAsync(GetPendingPaymentCountQuery query, CancellationToken cancellationToken)
        => _repository.CountUnsettledAsync(query.TenantId, cancellationToken);
}
