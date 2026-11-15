// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Leasing.Application.Queries;

// #7462 (DEC-268, D25-O4) — the rent half of a space's «надійшло»: kopecks of Settled charges in [From, To), counted once, by when they were settled. The students' half is Payments'; Web adds the two.
public sealed record SumRentSettledForLandlordQuery(TenantId LandlordTenantId, DateTimeOffset From, DateTimeOffset To);

public sealed class SumRentSettledForLandlordHandler
{
    private readonly IRentChargeRepository _repository;

    public SumRentSettledForLandlordHandler(IRentChargeRepository repository) => _repository = repository;

    public Task<long> HandleAsync(SumRentSettledForLandlordQuery query, CancellationToken cancellationToken)
        => _repository.SumSettledForLandlordInWindowAsync(query.LandlordTenantId, query.From, query.To, cancellationToken);
}
