// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Scheduling.Application.Queries;

public sealed record GetHallsQuery(TenantId TenantId);

public sealed class GetHallsHandler
{
    private readonly IHallRepository _halls;

    public GetHallsHandler(IHallRepository halls) => _halls = halls;

    public async Task<IReadOnlyList<HallDto>> HandleAsync(GetHallsQuery query, CancellationToken cancellationToken)
    {
        var halls = await _halls.GetByTenantAsync(query.TenantId, cancellationToken).ConfigureAwait(false);
        return halls.Select(HallDto.From).ToList();
    }
}
