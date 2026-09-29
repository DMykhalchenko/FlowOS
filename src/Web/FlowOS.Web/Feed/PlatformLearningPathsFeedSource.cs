// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.LearningPaths;
using FlowOS.Web.Localization;
using FlowOS.Web.Profile;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Feed;

// «Шляхи» wearing the TEACHER facet (#6270, DEC-146) — the actor-scoped twin of LearningPathsFeedSource,
// mirroring ContentPagesFeedSource/PlatformContentPagesFeedSource's own Host/Teacher split (#5013).
//
// LearningPath stopped being ITenantOwned-only once DEC-146 (#6304/#6305) shipped the dual PlanOwner
// model: a plan is now owned by a studio OR by a teacher (PlatformActorId, no tenant). Before this, a
// teacher with no studio of their own could never resolve ANY source for this cell — LearningPathsFeedSource
// required a tenant, so the cell simply never appeared for them, which is exactly the #6273 finding DEC-146
// exists to fix.
//
// Same non-time contract as the studio twin: a curriculum is a document with a lifecycle, not an event, so
// the window arguments this cell's caller carries are irrelevant here too (page-canon §6) — this source
// takes none at all, the same shape PlatformContentPagesFeedSource uses.
internal sealed class PlatformLearningPathsFeedSource
{
    // The whole actor's own plan set in one read — small by nature, the same assumption the studio twin
    // makes of a tenant's plan set (LearningPathsFeedSource's own PageRequest.Of(1, 500)).
    private const int AllPaths = 500;

    private readonly ILearningPathClient _learningPaths;
    private readonly IStringLocalizer<PublicResource> _localizer;

    public PlatformLearningPathsFeedSource(ILearningPathClient learningPaths, IStringLocalizer<PublicResource> localizer)
    {
        _learningPaths = learningPaths;
        _localizer = localizer;
    }

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var page = await _learningPaths
            .GetOwnedPathsAsync(PlanOwner.Practitioner(actorId), statusFilter: null, PageRequest.Of(1, AllPaths), cancellationToken)
            .ConfigureAwait(false);

        return page.Items
            .Select(p => (IEventFeedItem)new LearningPathFeedItem(
                p, LocalizeStatus(p.Status), ProfileMetaFormatter.Plural(_localizer, "LearningPath.StepCount", p.StepCount)))
            .ToList();
    }

    // Same leak-guard as the studio twin: LearningPathListItemDto.Status is a raw enum name and must not
    // reach the UI unlocalized. An unmapped status falls back to its own name rather than an empty row.
    private string LocalizeStatus(string status)
    {
        var localized = _localizer[$"LearningPath.{status}"];
        return localized.ResourceNotFound ? status : localized.Value;
    }
}
