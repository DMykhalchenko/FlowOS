// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Relationships.Application.Queries;

// New Students feed (F1a, #1624): the teacher's most-recently-established outgoing edges
// (teacher→student), newest first. Backs the «Нові учні» relationship feed.
public sealed record GetNewStudentsForTeacherQuery(PlatformActorId TeacherId, int Take = 20);

public sealed class GetNewStudentsForTeacherHandler
{
    private readonly IEdgeRepository _edges;

    public GetNewStudentsForTeacherHandler(IEdgeRepository edges) => _edges = edges;

    public Task<IReadOnlyList<RecentStudentEdge>> HandleAsync(
        GetNewStudentsForTeacherQuery query,
        CancellationToken cancellationToken)
        => _edges.GetRecentStudentsForTeacherAsync(query.TeacherId, query.Take, cancellationToken);
}
