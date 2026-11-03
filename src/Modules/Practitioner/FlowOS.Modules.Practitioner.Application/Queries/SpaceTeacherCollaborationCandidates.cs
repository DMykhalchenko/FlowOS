// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Domain.Collaborations;

namespace FlowOS.Modules.Practitioner.Application.Queries;

// #9400 (board NewChat) — the teachers a space works with through an ACTIVE collaboration, the same rule as SpaceTeacherCollaborationBasis: a paused
// or ended one is not the basis of a chat. The name is the practitioner profile's display name.
public sealed class SpaceTeacherCollaborationCandidates : ISpaceWriteCandidates
{
    private readonly IStudioCollaborationRepository _collaborations;
    private readonly IPractitionerProfileRepository _profiles;

    public SpaceTeacherCollaborationCandidates(IStudioCollaborationRepository collaborations, IPractitionerProfileRepository profiles)
    {
        _collaborations = collaborations;
        _profiles = profiles;
    }

    public async Task<IReadOnlyList<SpaceWriteCandidate>> ListAsync(TenantId space, CancellationToken cancellationToken)
    {
        var live = await _collaborations.GetLiveByTenantAsync(space, cancellationToken).ConfigureAwait(false);
        var actors = live.Where(c => c.Status == CollaborationStatus.Active).Select(c => c.PractitionerActorId).Distinct().ToList();
        if (actors.Count == 0)
            return [];

        var profiles = await _profiles.GetByActorIdsAsync(actors, cancellationToken).ConfigureAwait(false);
        return [.. profiles.Select(p => new SpaceWriteCandidate(p.ActorId, SpaceWriteCandidateKind.Teacher, p.DisplayName))];
    }
}
