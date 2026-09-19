// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Localization;
using FlowOS.Web.Memberships;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Feed;

// «Види абонементів» (#3731) — the studio's sellable MembershipPlan catalog, admin plan management folded straight
// into a feed cell rather than built as a dedicated CRUD screen (page-canon §6, "one design, one
// experience"). No time axis (a plan carries no timestamp), so — like «Товари» (#2512) — it takes no
// window: the whole tenant catalog loads and the feed's own search filters the loaded set.
internal sealed class MembershipPlansFeedSource
{
    private readonly IMembershipAdminClient _memberships;
    private readonly IStringLocalizer<PublicResource> _localizer;

    public MembershipPlansFeedSource(IMembershipAdminClient memberships, IStringLocalizer<PublicResource> localizer)
    {
        _memberships = memberships;
        _localizer = localizer;
    }

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        // activeOnly: false — the admin catalog must show a withdrawn plan too, so it can be re-activated
        // or edited (distinct from the storefront's #3739 active-only read).
        var plans = await _memberships.GetPlansAsync(tenantId, activeOnly: false, cancellationToken).ConfigureAwait(false);

        return plans
            .Select(p => (IEventFeedItem)new MembershipPlanFeedItem(p, _localizer["MembershipPlan.Withdrawn"]))
            .ToList();
    }
}
