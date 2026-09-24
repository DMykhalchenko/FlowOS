// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.LearningPaths;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Feed;

// «Навчання» (#5246, epic #4900) — the student's own enrollments, cross-tenant: every curriculum they are
// working through at every studio they hold a client relationship with. Actor-scoped, not tenant-scoped,
// mirroring FollowedPeopleFeedSource/CollaborationRequestsFeedSource — a dependent teacher with no tenant
// of their own is exactly who still holds a student facet and still needs this cell.
internal sealed class EnrollmentsFeedSource
{
    private readonly IEnrollmentClient _enrollments;
    private readonly IStringLocalizer<PublicResource> _localizer;

    public EnrollmentsFeedSource(IEnrollmentClient enrollments, IStringLocalizer<PublicResource> localizer)
    {
        _enrollments = enrollments;
        _localizer = localizer;
    }

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var summaries = await _enrollments.GetEnrollmentsForActorAsync(actorId, cancellationToken).ConfigureAwait(false);
        return summaries.Select(s => (IEventFeedItem)new EnrollmentFeedItem(s, SettledStatusLabel(s.Status))).ToList();
    }

    // #6108 — the eyebrow's main slot stays StudioName here (cross-tenant, needed — see EnrollmentFeedItem),
    // so only the settled half gets a resolved word at all; Active resolves to null and the row appends
    // nothing (EnrollmentFeedItem.StatusSuffix). Same ResourceNotFound fallback as ContentPagesFeedSource's
    // LocalizeStatus: a status shipped before its resx string should look untranslated, not blank.
    private string? SettledStatusLabel(string status)
    {
        if (status == "Active") return null;
        var localized = _localizer[$"Enrollment.{status}"];
        return localized.ResourceNotFound ? status : localized.Value;
    }
}
