// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// #9400 (board NewChat) — the other half of the teacher candidates, the same rule as SpaceTeacherLeadsBasis: the teacher leads in the space, i.e. the
// roster holds a row linked to their account. A row with no linked account is never a party (D24-I3) and is not listed.
public sealed class SpaceTeacherRosterCandidates : ISpaceWriteCandidates
{
    private readonly IStudioInstructorRepository _instructors;

    public SpaceTeacherRosterCandidates(IStudioInstructorRepository instructors) => _instructors = instructors;

    public async Task<IReadOnlyList<SpaceWriteCandidate>> ListAsync(TenantId space, CancellationToken cancellationToken)
    {
        var roster = await _instructors.GetByTenantAsync(space, cancellationToken).ConfigureAwait(false);
        return [.. roster
            .Where(i => i.LinkedActorId is not null)
            .Select(i => new SpaceWriteCandidate(i.LinkedActorId!.Value, SpaceWriteCandidateKind.Teacher, i.DisplayName))];
    }
}
