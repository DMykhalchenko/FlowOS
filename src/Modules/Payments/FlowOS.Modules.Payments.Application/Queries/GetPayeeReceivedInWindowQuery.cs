// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Queries;

// #7463 (DEC-269, D25-T3) — «надійшло» of a teacher: kopecks received in [From, To) by orders whose payee is that person. A studio's income is not in it.
public sealed record GetPayeeReceivedInWindowQuery(ConnectionOwner Payee, DateTimeOffset From, DateTimeOffset To);

public sealed class GetPayeeReceivedInWindowQueryHandler
{
    private readonly IPaymentRepository _repository;

    public GetPayeeReceivedInWindowQueryHandler(IPaymentRepository repository) => _repository = repository;

    public Task<long> HandleAsync(GetPayeeReceivedInWindowQuery query, CancellationToken cancellationToken)
        => _repository.SumReceivedByPayeeInWindowAsync(query.Payee, query.From, query.To, cancellationToken);
}
