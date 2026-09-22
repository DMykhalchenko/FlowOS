// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.LearningPaths;

namespace FlowOS.Web.Feed;

// «Навчання» (#5246, epic #4900) — the student's own enrollments, cross-tenant: every curriculum they are
// working through at every studio they hold a client relationship with. Actor-scoped, not tenant-scoped,
// mirroring FollowedPeopleFeedSource/CollaborationRequestsFeedSource — a dependent teacher with no tenant
// of their own is exactly who still holds a student facet and still needs this cell.
internal sealed class EnrollmentsFeedSource
{
    private readonly IEnrollmentClient _enrollments;

    public EnrollmentsFeedSource(IEnrollmentClient enrollments) => _enrollments = enrollments;

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var summaries = await _enrollments.GetEnrollmentsForActorAsync(actorId, cancellationToken).ConfigureAwait(false);
        return summaries.Select(s => (IEventFeedItem)new EnrollmentFeedItem(s)).ToList();
    }
}
