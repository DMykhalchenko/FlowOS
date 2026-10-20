// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Leasing.Application.Queries;

public sealed record GetRentalTermsQuery(TenantId LandlordTenantId, Guid? HallId);

// The terms that APPLY to a hall: its own row if it has one, otherwise the studio's default, otherwise none — the studio never set any, which
// reads as «not for rent» (DEC-362 B-1). A null hall asks for the default row only.
public sealed class GetRentalTermsHandler
{
    private readonly IRentalTermsRepository _terms;

    public GetRentalTermsHandler(IRentalTermsRepository terms) => _terms = terms;

    public async Task<RentalTermsDto?> HandleAsync(GetRentalTermsQuery query, CancellationToken cancellationToken)
    {
        var resolved = await _terms.ResolveAsync(query.LandlordTenantId, query.HallId, cancellationToken).ConfigureAwait(false);

        return resolved is null ? null : RentalTermsDto.From(resolved, query.HallId);
    }
}
