// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Relationships.Application.Queries;

public sealed record IsFollowingQuery(PlatformActorId FollowerId, PlatformActorId FollowedId);

public sealed class IsFollowingHandler
{
    private readonly IEdgeRepository _edges;

    public IsFollowingHandler(IEdgeRepository edges) => _edges = edges;

    public Task<bool> HandleAsync(IsFollowingQuery query, CancellationToken cancellationToken)
        => _edges.IsFollowingAsync(query.FollowerId, FollowedRef.ForActor(query.FollowedId), cancellationToken);
}
