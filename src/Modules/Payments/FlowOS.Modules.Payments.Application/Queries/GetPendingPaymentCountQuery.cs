// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;

namespace FlowOS.Modules.Payments.Application.Queries;

// The number on the «Оплати» ring cell (#5942, owner ruling 2026-09-20): the unsettled half the cell
// already places above «зараз» — `Pending` rows, each one a move the operator has yet to make (Accept).
// Settled rows (Completed/Accepted/Failed/Refunded/Expired) are the history below it and are not counted:
// they would turn the badge into the tenant's whole payment ledger, a digit that only grows.
//
// It reuses IPaymentRepository.CountByTenantAsync — a SELECT COUNT(*) with no projection — rather than
// the cell's own GetTenantPaymentsInWindowQuery, because the ring must resolve this without loading the
// cell (the four merged reads «Оплати» performs on selection are exactly what it must not trigger).
public sealed record GetPendingPaymentCountQuery(TenantId TenantId);

public sealed class GetPendingPaymentCountQueryHandler
{
    private readonly IPaymentRepository _repository;

    public GetPendingPaymentCountQueryHandler(IPaymentRepository repository) => _repository = repository;

    public Task<int> HandleAsync(GetPendingPaymentCountQuery query, CancellationToken cancellationToken)
        => _repository.CountByTenantAsync(query.TenantId, PaymentStatus.Pending, cancellationToken);
}
