// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Attendance;

namespace FlowOS.Web.Notifications;

// Who a CollaborationRecommended notification is for, and under which tenant it is filed. The handler writes the
// InApp rows and the Email fallback sweeper re-finds them later; both ask here, so the two cannot drift into
// addressing different people for one recommendation.
public sealed class CollaborationRecommendationAddressingResolver
{
    private readonly ITenantHostLister _hosts;

    public CollaborationRecommendationAddressingResolver(ITenantHostLister hosts) => _hosts = hosts;

    // StudioToPractitioner: the practitioner, who may teach nowhere yet — filed under TenantId.Platform, like the
    // session-interest request. PractitionerToStudio: EVERY host of the studio (any of them may act or dismiss,
    // #6771 decision 6), filed under the studio's own tenant so the studio sees only what is addressed to it.
    // An empty list is a studio with no Host account — nobody to tell, not an error.
    public async Task<CollaborationRecommendationAddressing> ResolveAsync(
        RecommendationDirection direction, Guid studioId, PlatformActorId practitioner, CancellationToken cancellationToken)
    {
        if (direction == RecommendationDirection.StudioToPractitioner)
            return new CollaborationRecommendationAddressing(TenantId.Platform, [RecipientRef.ForActor(practitioner.Value).ToString()]);

        var studio = new TenantId(studioId);
        var hosts = await _hosts.ListHostActorsAsync(studio, cancellationToken).ConfigureAwait(false);
        return new CollaborationRecommendationAddressing(
            studio, hosts.Select(h => RecipientRef.ForActor(h.Value).ToString()).ToList());
    }
}
