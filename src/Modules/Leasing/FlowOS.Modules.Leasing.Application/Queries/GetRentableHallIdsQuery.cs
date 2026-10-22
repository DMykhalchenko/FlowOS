// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Commands;

namespace FlowOS.Modules.Leasing.Application.Queries;

// NewSpaceQuota names the hall that is for rent now («зараз це «Світло»»): which halls count, by the SAME arithmetic as the quota row and the guard on SetRentalTerms,
// the oldest hall first. Leasing knows the ids only; the names are Scheduling's, and the Web layer joins them.
public sealed record GetRentableHallIdsQuery(TenantId LandlordTenantId);

public sealed class GetRentableHallIdsHandler
{
    private readonly IRentalTermsRepository _terms;
    private readonly IStudioHallDirectory _halls;

    public GetRentableHallIdsHandler(IRentalTermsRepository terms, IStudioHallDirectory halls)
    {
        _terms = terms;
        _halls = halls;
    }

    public async Task<IReadOnlyList<Guid>> HandleAsync(GetRentableHallIdsQuery query, CancellationToken cancellationToken)
    {
        var halls = await _halls.ListHallIdsAsync(query.LandlordTenantId, cancellationToken).ConfigureAwait(false);
        var rows = await _terms.ListForTenantAsync(query.LandlordTenantId, cancellationToken).ConfigureAwait(false);

        return RentableHallQuota.RentableHalls(halls, RentableHallQuota.Snapshot(rows));
    }
}
