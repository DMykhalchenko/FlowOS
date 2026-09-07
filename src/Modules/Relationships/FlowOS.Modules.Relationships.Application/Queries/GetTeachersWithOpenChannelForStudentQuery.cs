// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Relationships.Application.Queries;

// #5329 — the query a revoke surface reads before offering the action: teachers who currently
// hold channel-right for this student (IsChannelOpen == true only; see IEdgeRepository).
public sealed record GetTeachersWithOpenChannelForStudentQuery(PlatformActorId StudentId);

public sealed class GetTeachersWithOpenChannelForStudentHandler
{
    private readonly IEdgeRepository _edges;

    public GetTeachersWithOpenChannelForStudentHandler(IEdgeRepository edges) => _edges = edges;

    public Task<IReadOnlyList<PlatformActorId>> HandleAsync(GetTeachersWithOpenChannelForStudentQuery query, CancellationToken cancellationToken)
        => _edges.GetTeachersWithOpenChannelForStudentAsync(query.StudentId, cancellationToken);
}
