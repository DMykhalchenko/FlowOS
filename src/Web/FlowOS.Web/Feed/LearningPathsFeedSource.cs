// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.LearningPaths;
using FlowOS.Web.Localization;
using FlowOS.Web.Profile;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Feed;

// «Шляхи» (#5243, epic #4900) — the studio's authored learning paths, replacing nothing (the domain
// shipped with no surface at all, #4900). Not a dual-source cell like «Сторінки»: LearningPath is
// ITenantOwned only, so unlike Content Hub's Host-tenant/Teacher-platform split there is exactly ONE data
// source per tenant, and both facets read the same set (docs/ui/pages/me/feed/spec.md → «Шляхи»).
//
// A curriculum is a document with a lifecycle, not an event — the admin/content precedent, extended
// (page-canon §6): what bounds this cell is the tenant's own (small) path set, not a date window, so
// status is read as null and the page is sized to cover the whole set in one read (the «Види
// абонементів»/«Товари»/«Сторінки» shape).
internal sealed class LearningPathsFeedSource
{
    private readonly ILearningPathClient _learningPaths;
    private readonly IStringLocalizer<PublicResource> _localizer;

    public LearningPathsFeedSource(ILearningPathClient learningPaths, IStringLocalizer<PublicResource> localizer)
    {
        _learningPaths = learningPaths;
        _localizer = localizer;
    }

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        var page = await _learningPaths
            .GetTenantPathsAsync(tenantId, statusFilter: null, PageRequest.Of(1, 500), cancellationToken)
            .ConfigureAwait(false);

        return page.Items
            .Select(p => (IEventFeedItem)new LearningPathFeedItem(
                p, LocalizeStatus(p.Status), ProfileMetaFormatter.Plural(_localizer, "LearningPath.StepCount", p.StepCount)))
            .ToList();
    }

    // LearningPathListItemDto.Status is LearningPathStatus.ToString() — a raw enum name that must not
    // reach the UI unlocalized. An unmapped status falls back to its own name rather than to an empty
    // row, the same rule ContentPagesFeedSource.LocalizeStatus follows.
    private string LocalizeStatus(string status)
    {
        var localized = _localizer[$"LearningPath.{status}"];
        return localized.ResourceNotFound ? status : localized.Value;
    }
}
