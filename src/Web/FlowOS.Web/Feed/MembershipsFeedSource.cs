// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Localization;
using FlowOS.Web.Memberships;
using FlowOS.Web.Profile;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Feed;

// «Абонементи» (#2529, epic #2473) — the studio's memberships, replacing the retired /admin/memberships
// screen (which showed NOTHING until you picked a client). The window is over ValidUntil: the cell answers
// "what is running out, and when", which is the operator's real question and the domain's own axis.
internal sealed class MembershipsFeedSource
{
    private readonly IMembershipAdminClient _memberships;
    private readonly IStringLocalizer<PublicResource> _localizer;
    private readonly IPersonAvatarClient _personAvatar;

    public MembershipsFeedSource(IMembershipAdminClient memberships, IStringLocalizer<PublicResource> localizer, IPersonAvatarClient personAvatar)
    {
        _memberships = memberships;
        _localizer = localizer;
        _personAvatar = personAvatar;
    }

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var memberships = await _memberships
            .GetInWindowAsync(tenantId, from, to, cancellationToken).ConfigureAwait(false);

        var faces = await _personAvatar
            .GetManyAsync(
                [.. memberships.Where(m => m.ClientActorId.HasValue).Select(m => new PlatformActorId(m.ClientActorId!.Value)).Distinct()],
                cancellationToken)
            .ConfigureAwait(false);

        return memberships
            .Select(m =>
            {
                var who = Who(m);
                var state = State(m);
                return (IEventFeedItem)new MembershipFeedItem(
                    m, $"{who} · {state}",
                    m.ClientActorId is { } actorId && faces.TryGetValue(actorId, out var face) ? face : null,
                    who, state);
            })
            .ToList();
    }

    private string Who(TenantMembershipView m) =>
        string.IsNullOrWhiteSpace(m.ClientDisplayName) ? _localizer["Achievement.UnknownClient"].Value : m.ClientDisplayName;

    // "3 visits left" — or, when there are none left, the row SAYS SO. A spent membership is still 'Active' and
    // still in date: nothing in its status reveals that it can no longer be used, and an operator reading only
    // the status would be misled.
    private string State(TenantMembershipView m)
    {
        // Past its term (#8655): expiry is derived from ValidUntil and never stored, so the row says it — before
        // the status, because a suspended membership past its term is over, not merely paused.
        if (m.HasLapsed)
            return LocalizeStatus("Expired");

        if (m.Status != nameof(Modules.Memberships.Domain.Aggregates.MembershipStatus.Active))
            return LocalizeStatus(m.Status);

        if (m.IsUnlimited)
            return _localizer["Membership.Unlimited"];

        return m.RemainingVisits <= 0
            ? _localizer["Membership.Spent"]
            : _localizer["Membership.VisitsLeft", m.RemainingVisits];
    }

    private string LocalizeStatus(string status)
    {
        var localized = _localizer[$"MembershipStatus.{status}"];
        return localized.ResourceNotFound ? status : localized.Value;
    }
}
