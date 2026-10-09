// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Gamification;
using FlowOS.Web.Localization;
using FlowOS.Web.Profile;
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
    private readonly IPersonAvatarClient _personAvatar;

    public AchievementsFeedSource(
        IGamificationAdminClient achievements,
        IStringLocalizer<PublicResource> localizer,
        IPersonAvatarClient personAvatar)
    {
        _achievements = achievements;
        _localizer = localizer;
        _personAvatar = personAvatar;
    }

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var achievements = await _achievements
            .GetInWindowAsync(tenantId, from, to, cancellationToken).ConfigureAwait(false);

        var unknownClient = _localizer["Achievement.UnknownClient"];

        var faces = await _personAvatar
            .GetManyAsync(
                [.. achievements.Where(a => a.ClientActorId.HasValue).Select(a => new PlatformActorId(a.ClientActorId!.Value)).Distinct()],
                cancellationToken)
            .ConfigureAwait(false);

        return achievements
            .Select(a => (IEventFeedItem)new AchievementFeedItem(
                a, LocalizeType(a.Type), unknownClient,
                a.ClientActorId is { } actorId && faces.TryGetValue(actorId, out var face) ? face : null))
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
