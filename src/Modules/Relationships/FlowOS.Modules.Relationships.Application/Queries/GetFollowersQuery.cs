// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Relationships.Application.Queries;

// #4907 — reverse of GetFollowedActorsQuery: who follows this actor.
public sealed record GetFollowersQuery(PlatformActorId FollowedId);

public sealed class GetFollowersHandler
{
    private readonly IEdgeRepository _edges;

    public GetFollowersHandler(IEdgeRepository edges) => _edges = edges;

    public Task<IReadOnlyList<PlatformActorId>> HandleAsync(GetFollowersQuery query, CancellationToken cancellationToken)
        => _edges.GetFollowersAsync(query.FollowedId, cancellationToken);
}
