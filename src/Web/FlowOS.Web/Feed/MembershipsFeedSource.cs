// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Localization;
using FlowOS.Web.Memberships;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Feed;

// «Абонементи» (#2529, epic #2473) — the studio's memberships, replacing the retired /admin/memberships
// screen (which showed NOTHING until you picked a client). The window is over ValidUntil: the cell answers
// "what is running out, and when", which is the operator's real question and the domain's own axis.
internal sealed class MembershipsFeedSource
{
    private readonly IMembershipAdminClient _memberships;
    private readonly IStringLocalizer<PublicResource> _localizer;

    public MembershipsFeedSource(IMembershipAdminClient memberships, IStringLocalizer<PublicResource> localizer)
    {
        _memberships = memberships;
        _localizer = localizer;
    }

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var memberships = await _memberships
            .GetInWindowAsync(tenantId, from, to, cancellationToken).ConfigureAwait(false);

        return memberships
            .Select(m => (IEventFeedItem)new MembershipFeedItem(m, ContextLine(m)))
            .ToList();
    }

    // "Daria Koval · 3 visits left" — or, when there are none left, the row SAYS SO. A spent membership is
    // still 'Active' and still in date: nothing in its status reveals that it can no longer be used, and an
    // operator reading only the status would be misled.
    private string ContextLine(TenantMembershipView m)
    {
        var who = m.ClientDisplayName ?? _localizer["Achievement.UnknownClient"].Value;

        if (m.Status != nameof(Modules.Memberships.Domain.Aggregates.MembershipStatus.Active))
            return $"{who} · {LocalizeStatus(m.Status)}";

        return m.RemainingVisits <= 0
            ? $"{who} · {_localizer["Membership.Spent"]}"
            : $"{who} · {_localizer["Membership.VisitsLeft", m.RemainingVisits]}";
    }

    private string LocalizeStatus(string status)
    {
        var localized = _localizer[$"MembershipStatus.{status}"];
        return localized.ResourceNotFound ? status : localized.Value;
    }
}
