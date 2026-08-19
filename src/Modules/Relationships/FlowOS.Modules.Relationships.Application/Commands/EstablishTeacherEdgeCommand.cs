// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;

namespace FlowOS.Modules.Relationships.Application.Commands;

public sealed record EstablishTeacherEdgeCommand(PlatformActorId TeacherId, PlatformActorId StudentId);

public sealed class EstablishTeacherEdgeHandler
{
    private readonly IEdgeRepository _edges;

    public EstablishTeacherEdgeHandler(IEdgeRepository edges) => _edges = edges;

    public async Task HandleAsync(EstablishTeacherEdgeCommand command, CancellationToken cancellationToken)
    {
        var existing = await _edges.FindTeacherEdgeAsync(command.TeacherId, command.StudentId, cancellationToken).ConfigureAwait(false);
        if (existing is not null) return;

        var edge = TeacherStudentEdge.Open(command.TeacherId, command.StudentId);
        await _edges.AddTeacherEdgeAsync(edge, cancellationToken).ConfigureAwait(false);
        await _edges.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
