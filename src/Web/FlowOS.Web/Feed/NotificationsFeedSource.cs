// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Localization;
using FlowOS.Web.Notifications;
using FlowOS.Web.Profile;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Feed;

// «Повідомлення» (#2514, epic #2473; renamed from «Сповіщення» #6266) — the studio's notification
// requests, replacing the retired
// /admin/notifications screen. A WINDOW over every status, not a pending-only list: status is what places a
// row on the axis (requested above «зараз», sent/failed below), so filtering by it here would throw away
// the fact the cell is built on — the same reason PaymentsFeedSource must not filter (#2479).
internal sealed class NotificationsFeedSource
{
    private readonly INotificationsAdminClient _notifications;
    private readonly IStringLocalizer<PublicResource> _localizer;
    private readonly IStringLocalizer<SharedResource> _shared;
    private readonly INotificationLabelResolver _labels;
    private readonly IPersonAvatarClient _personAvatar;

    public NotificationsFeedSource(
        INotificationsAdminClient notifications,
        IStringLocalizer<PublicResource> localizer,
        IStringLocalizer<SharedResource> shared,
        INotificationLabelResolver labels,
        IPersonAvatarClient personAvatar)
    {
        _notifications = notifications;
        _localizer = localizer;
        _shared = shared;
        _labels = labels;
        _personAvatar = personAvatar;
    }

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var notifications = await _notifications
            .GetInWindowAsync(tenantId.Value, from, to, cancellationToken).ConfigureAwait(false);

        var faces = await _personAvatar
            .GetManyAsync(
                [.. notifications.Where(n => n.RecipientActorId.HasValue).Select(n => new PlatformActorId(n.RecipientActorId!.Value)).Distinct()],
                cancellationToken)
            .ConfigureAwait(false);

        return notifications
            .Select(n => (IEventFeedItem)new NotificationFeedItem(
                n,
                _labels.Label(n.TemplateKey),
                Localize($"NotificationStatus.{n.Status}", n.Status),
                // #2835 — §8 forbids a raw GUID reaching the UI. A recipient the client could resolve (a
                // client via CRM, an actor via their practitioner profile) carries a real name; one it could
                // not resolve gets a generic label, NEVER the raw `actor:<guid>` / `client:<guid>` ref.
                n.RecipientDisplayName ?? _shared["Notifications.RecipientUnknown"].Value,
                n.RecipientActorId is { } actorId && faces.TryGetValue(actorId, out var face) ? face : null))
            .ToList();
    }

    // An unmapped key falls back to itself rather than to an empty row — a new status shipping before its
    // resource string should look untranslated, not invisible.
    private string Localize(string key, string fallback)
    {
        var localized = _localizer[key];
        return localized.ResourceNotFound ? fallback : localized.Value;
    }
}
