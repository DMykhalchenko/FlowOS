// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Relationships.Application.Queries;

// DEC-270 (#7464) — what a host sees of demand: aggregates from AggregateDisclosure.MinimumGroupSize people, without names. Read by the owner
// and administrators of the space (Q4, ISpaceAuthority); a teacher reads only their own requests (GetPractitionerOpenInterestRequestsQuery).
public sealed record GetSpaceDemandQuery(PlatformActorId Actor, TenantId Space, string TimeZoneId);

public sealed class GetSpaceDemandHandler
{
    private readonly ISpaceAuthority _authority;
    private readonly ISpaceDemandReader _reader;

    public GetSpaceDemandHandler(ISpaceAuthority authority, ISpaceDemandReader reader)
    {
        _authority = authority;
        _reader = reader;
    }

    public async Task<SpaceDemandDto> HandleAsync(GetSpaceDemandQuery query, CancellationToken cancellationToken)
    {
        if (!await _authority.IsOwnerOrAdminAsync(query.Actor, query.Space, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException("relationships.space_demand_forbidden");

        var requests = await _reader.GetSessionRequestGroupsAsync(query.Space, query.TimeZoneId, cancellationToken).ConfigureAwait(false);
        var disciplines = await _reader.GetDisciplineInterestGroupsAsync(query.Space, cancellationToken).ConfigureAwait(false);

        // The reader already filters in SQL; the second check here is the same constant, so a reader that forgot it still cannot leak a group of two.
        return new SpaceDemandDto(
            [.. requests.Where(r => AggregateDisclosure.IsDisclosable(r.People))],
            [.. disciplines.Where(d => AggregateDisclosure.IsDisclosable(d.People))]);
    }
}
