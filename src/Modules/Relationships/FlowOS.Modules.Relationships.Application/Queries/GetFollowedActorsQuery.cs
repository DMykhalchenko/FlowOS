// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Relationships.Application.Queries;

public sealed record GetFollowedActorsQuery(PlatformActorId FollowerId);

public sealed class GetFollowedActorsHandler
{
    private readonly IEdgeRepository _edges;

    public GetFollowedActorsHandler(IEdgeRepository edges) => _edges = edges;

    public Task<IReadOnlyList<PlatformActorId>> HandleAsync(GetFollowedActorsQuery query, CancellationToken cancellationToken)
        => _edges.GetFollowedActorsAsync(query.FollowerId, cancellationToken);
}
