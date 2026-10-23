// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Relationships.Application.Queries;

// #7572 (DEC-311 item 5, D36-K-P1) — the followers number in the head of /p and on the catalog card: a count of
// FollowEdge per actor, without names. Batch by design — the catalog asks for a page of actors at once, and N
// single reads would be the N+1 the batch read (#7573) exists to avoid.
public sealed record CountActorFollowersQuery(IReadOnlyCollection<PlatformActorId> Actors);

public sealed class CountActorFollowersHandler
{
    private readonly IEdgeRepository _edges;

    public CountActorFollowersHandler(IEdgeRepository edges) => _edges = edges;

    public Task<IReadOnlyDictionary<Guid, int>> HandleAsync(CountActorFollowersQuery query, CancellationToken cancellationToken)
        => _edges.CountActorFollowersAsync(query.Actors, cancellationToken);
}
