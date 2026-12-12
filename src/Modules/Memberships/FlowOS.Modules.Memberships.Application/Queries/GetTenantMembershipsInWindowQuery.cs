// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Memberships.Application.Queries;

// The read behind the «Абонементи» feed cell (#2529, epic #2473): every membership of the tenant whose
// validity ENDS in [From, To], any status — plus every Active one that ends after To (#12718: an unlimited membership
// ends decades ahead and is still running). The domain hands the cell its axis — ValidUntil is a real
// instant, so "what is running out, and when" is a projection, not an invention. Status is not filtered:
// it places the row (still-valid above «зараз», expired below), it does not select which rows exist.
// StudioToday (#8655): whether a row is past its term is answered for the studio's day, not read from Status.
public sealed record GetTenantMembershipsInWindowQuery(TenantId TenantId, DateTimeOffset From, DateTimeOffset To, DateOnly StudioToday);

public sealed class GetTenantMembershipsInWindowQueryHandler
{
    private readonly IMembershipRepository _repository;

    public GetTenantMembershipsInWindowQueryHandler(IMembershipRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<MembershipDto>> HandleAsync(
        GetTenantMembershipsInWindowQuery query, CancellationToken cancellationToken)
    {
        var memberships = await _repository
            .GetExpiringInWindowAsync(query.TenantId, query.From, query.To, cancellationToken)
            .ConfigureAwait(false);

        return memberships.Select(m => MembershipDto.From(m, query.StudioToday) with { ConsumedVisits = m.ConsumedVisits.Count }).ToList();
    }
}
