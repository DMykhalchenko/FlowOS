// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Public;

namespace FlowOS.Web.LearningPaths;

public sealed class LearningPlanOffersClient(IPractitionerClient practitioners, PublicSpaceGate gate, IPlanStartClient plans) : ILearningPlanOffersClient
{
    public async Task<IReadOnlyList<PublicPlanView>?> GetAsync(PlanPageKind page, string slug, PlatformActorId viewer, CancellationToken cancellationToken) =>
        await OwnerAsync(page, slug, viewer, cancellationToken).ConfigureAwait(false) is { } owner
            ? await plans.GetPlansAsync(owner, cancellationToken).ConfigureAwait(false)
            : null;

    public async Task<StartedLearningPlan?> StartAsync(PlanPageKind page, string slug, Guid planId, PlatformActorId student, CancellationToken cancellationToken) =>
        await OwnerAsync(page, slug, student, cancellationToken).ConfigureAwait(false) is { } owner
            ? new StartedLearningPlan(await plans.StartAsync(owner, planId, student, cancellationToken).ConfigureAwait(false))
            : null;

    private async Task<PlanOwner?> OwnerAsync(PlanPageKind page, string slug, PlatformActorId viewer, CancellationToken cancellationToken)
    {
        if (page == PlanPageKind.Space)
            return await gate.FindAsync(slug, viewer, cancellationToken).ConfigureAwait(false) is { } space ? PlanOwner.Studio(space) : null;

        return await practitioners.GetPublicProfileBySlugAsync(slug, cancellationToken).ConfigureAwait(false) is { } profile
            ? PlanOwner.Practitioner(new PlatformActorId(profile.ActorId))
            : null;
    }
}
