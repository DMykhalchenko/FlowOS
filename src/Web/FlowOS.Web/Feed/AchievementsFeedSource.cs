using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Gamification;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Feed;

// «Досягнення» (#2506, epic #2473) — every achievement unlocked in the tenant within the window, across
// all clients, newest first. This is the inverse of the retired /admin/gamification screen, which asked
// you to pick a client before it would show anything: the operator's real question is "who is
// progressing?", not "what has this one client earned?".
//
// The cell is purely historical — an unlock already happened — so unlike «Оплати» it has no half above
// «зараз». That is not a degenerate feed; it is what a projection of facts looks like on a time axis.
internal sealed class AchievementsFeedSource
{
    private readonly IGamificationAdminClient _achievements;
    private readonly IStringLocalizer<PublicResource> _localizer;
    private readonly IProEntitlementQuery _entitlement;

    public AchievementsFeedSource(IGamificationAdminClient achievements, IStringLocalizer<PublicResource> localizer, IProEntitlementQuery entitlement)
    {
        _achievements = achievements;
        _localizer = localizer;
        _entitlement = entitlement;
    }

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        // #3182 — Gamification is a Pro feature: a non-Pro studio has no «Досягнення» cell. Returning empty
        // drops the cell from the ring (the feed omits an empty source), so nav follows automatically — the
        // studio never accrued anything either (the trigger is gated too), so this is not hiding real data.
        if (!await _entitlement.IsProAsync(tenantId, cancellationToken).ConfigureAwait(false))
            return [];

        var achievements = await _achievements
            .GetInWindowAsync(tenantId, from, to, cancellationToken).ConfigureAwait(false);

        var unknownClient = _localizer["Achievement.UnknownClient"];

        return achievements
            .Select(a => (IEventFeedItem)new AchievementFeedItem(a, LocalizeType(a.Type), unknownClient))
            .ToList();
    }

    // AchievementDto.Type is AchievementType.ToString() — a raw enum name. It must not reach the UI
    // unlocalized (the leak #2440 fixed for payment status). An unmapped type falls back to its own name
    // rather than to an empty row: a new AchievementType shipping without a resource string should look
    // untranslated, not invisible.
    private string LocalizeType(string type)
    {
        var localized = _localizer[$"Achievement.{type}"];
        return localized.ResourceNotFound ? type : localized.Value;
    }
}
