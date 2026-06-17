using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Relationships.Application.Queries;

public sealed record GetTeachersForStudentQuery(PlatformActorId StudentId);

public sealed class GetTeachersForStudentHandler
{
    private readonly IEdgeRepository _edges;

    public GetTeachersForStudentHandler(IEdgeRepository edges) => _edges = edges;

    public Task<IReadOnlyList<PlatformActorId>> HandleAsync(GetTeachersForStudentQuery query, CancellationToken cancellationToken)
        => _edges.GetTeachersForStudentAsync(query.StudentId, cancellationToken);
}
