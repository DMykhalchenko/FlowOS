// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Relationships.Application.Queries;

// «Люди» (#6950, space lens) — the number of people following a studio. A count on purpose: whether the studio
// may see WHO follows it is a separate decision (#7024); this answers only "how many".
public sealed record CountStudioFollowersQuery(TenantId Studio);

public sealed class CountStudioFollowersHandler
{
    private readonly IEdgeRepository _edges;

    public CountStudioFollowersHandler(IEdgeRepository edges) => _edges = edges;

    public Task<int> HandleAsync(CountStudioFollowersQuery query, CancellationToken cancellationToken)
        => _edges.CountStudioFollowersAsync(query.Studio, cancellationToken);
}
