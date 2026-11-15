// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Payments.Application.Queries;

// #7462 (DEC-268, D25-O4) — the students' half of a space's «надійшло»: kopecks received in [From, To). The rent half is Leasing's and is added in Web, the two modules never meet.
public sealed record GetTenantReceivedInWindowQuery(TenantId TenantId, DateTimeOffset From, DateTimeOffset To);

public sealed class GetTenantReceivedInWindowQueryHandler
{
    private readonly IPaymentRepository _repository;

    public GetTenantReceivedInWindowQueryHandler(IPaymentRepository repository) => _repository = repository;

    public Task<long> HandleAsync(GetTenantReceivedInWindowQuery query, CancellationToken cancellationToken)
        => _repository.SumReceivedByTenantInWindowAsync(query.TenantId, query.From, query.To, cancellationToken);
}
