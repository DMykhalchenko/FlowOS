// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Relationships.Application.Queries;

public sealed record GetStudentsForTeacherQuery(PlatformActorId TeacherId);

public sealed class GetStudentsForTeacherHandler
{
    private readonly IEdgeRepository _edges;

    public GetStudentsForTeacherHandler(IEdgeRepository edges) => _edges = edges;

    public Task<IReadOnlyList<PlatformActorId>> HandleAsync(GetStudentsForTeacherQuery query, CancellationToken cancellationToken)
        => _edges.GetStudentsForTeacherAsync(query.TeacherId, cancellationToken);
}
