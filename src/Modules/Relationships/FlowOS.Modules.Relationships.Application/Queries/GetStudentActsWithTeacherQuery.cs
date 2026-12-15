// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Relationships.Application.Queries;

// #12907 — the student's own view of one teacher: the count of attended classes and the last one. Joins only on TeacherId
// and ClientActorId (INV-REL-003) and reads the same append-only chain the teacher's card reads.
public sealed record GetStudentActsWithTeacherQuery(PlatformActorId TeacherId, PlatformActorId StudentId);

public sealed record StudentActsWithTeacher(int Count, DateTimeOffset? LastAt);

public sealed class GetStudentActsWithTeacherHandler
{
    private readonly ITeacherClientRepository _repository;

    public GetStudentActsWithTeacherHandler(ITeacherClientRepository repository) => _repository = repository;

    public async Task<StudentActsWithTeacher> HandleAsync(GetStudentActsWithTeacherQuery query, CancellationToken cancellationToken)
    {
        var (count, last) = await _repository.GetActSummaryAsync(query.TeacherId, query.StudentId, cancellationToken).ConfigureAwait(false);
        return new StudentActsWithTeacher(count, last);
    }
}
