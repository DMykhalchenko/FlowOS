// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Relationships.Application.Queries;

// #6306 (DEC-146 (item 5 is DEC-154's) rule 4) — the one-fact check a teacher-plan enrolment needs before it may fire: does
// this teacher currently hold an OPEN TeacherStudentEdge with this actor. "Open" means the same thing
// GetTeachersWithOpenChannelForStudentHandler already filters on — a row exists (SeverTeacherEdgeHandler
// hard-deletes a severed edge, so existence alone already excludes that case) AND IsChannelOpen == true
// (RevokeChannel() is the soft, student-initiated close; the row survives but stops counting as open).
// LearningPaths must not reference Relationships (#6306's own AC) — this stays a small, generic
// Relationships query, and the Web layer (EnrollmentClient) is what calls it before composing an enrol.
public sealed record IsOpenTeacherEdgeQuery(PlatformActorId TeacherId, PlatformActorId StudentId);

public sealed class IsOpenTeacherEdgeHandler
{
    private readonly IEdgeRepository _edges;

    public IsOpenTeacherEdgeHandler(IEdgeRepository edges) => _edges = edges;

    public async Task<bool> HandleAsync(IsOpenTeacherEdgeQuery query, CancellationToken cancellationToken)
    {
        var edge = await _edges.FindTeacherEdgeAsync(query.TeacherId, query.StudentId, cancellationToken).ConfigureAwait(false);
        return edge is { IsChannelOpen: true };
    }
}
