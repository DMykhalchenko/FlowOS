// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Relationships.Application.Queries;

/// <summary>
/// The write basis «відгукнувся на запит» (D52-X63d item 1, #12156): the teacher answered «Відгукнутися» to a request of this space, and that request is
/// open or ended less than 30 days ago. Behind <c>Release.Relationships.SeekTeacher</c>: with the flag off the basis answers false and no conversation opens.
/// </summary>
public sealed class SpaceResponseWriteBasis(ITeacherSeekRepository requests, IReleaseFlagGate releases, TimeProvider time) : ISpaceResponseWriteBasis
{
    public async Task<bool> RespondedToSpaceAsync(TenantId space, PlatformActorId teacher, CancellationToken cancellationToken)
    {
        if (!releases.IsEnabled(ReleaseFlags.RelationshipsSeekTeacher))
            return false;

        var now = time.GetUtcNow();
        var answered = await requests.GetRespondedRequestsAsync(space, teacher, cancellationToken).ConfigureAwait(false);
        return answered.Any(request => request.KeepsWriteBasisAt(now));
    }
}
