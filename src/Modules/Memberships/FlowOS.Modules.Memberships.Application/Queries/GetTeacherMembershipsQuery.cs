// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Memberships.Application.Queries;

// DEC-417 (#9266) — «Мої учні» (D27-T6): the teacher's own packages for a page of their students. Keyed by the teacher, so a
// studio's membership of the same person is never in the answer.
public sealed record GetTeacherMembershipsForStudentsQuery(PlatformActorId TeacherId, IReadOnlyCollection<PlatformActorId> StudentIds);

public sealed class GetTeacherMembershipsForStudentsHandler
{
    private readonly ITeacherMembershipRepository _repository;
    public GetTeacherMembershipsForStudentsHandler(ITeacherMembershipRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<TeacherMembershipDto>> HandleAsync(
        GetTeacherMembershipsForStudentsQuery query, CancellationToken cancellationToken)
    {
        if (query.StudentIds.Count == 0)
            return [];

        var sold = await _repository.GetSoldToAsync(query.TeacherId, query.StudentIds, cancellationToken).ConfigureAwait(false);
        return sold.Select(TeacherMembershipDto.From).ToList();
    }
}

public sealed record GetTeacherMembershipPlansQuery(PlatformActorId TeacherId);

public sealed class GetTeacherMembershipPlansHandler
{
    private readonly ITeacherMembershipRepository _repository;
    public GetTeacherMembershipPlansHandler(ITeacherMembershipRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<TeacherMembershipPlanDto>> HandleAsync(
        GetTeacherMembershipPlansQuery query, CancellationToken cancellationToken)
    {
        var plans = await _repository.GetPlansAsync(query.TeacherId, cancellationToken).ConfigureAwait(false);
        return plans.Select(TeacherMembershipPlanDto.From).ToList();
    }
}
