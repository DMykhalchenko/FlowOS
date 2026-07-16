using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Localization;
using FlowOS.Web.Notifications;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Feed;

// «Сповіщення» (#2514, epic #2473) — the studio's notification requests, replacing the retired
// /admin/notifications screen. A WINDOW over every status, not a pending-only list: status is what places a
// row on the axis (requested above «зараз», sent/failed below), so filtering by it here would throw away
// the fact the cell is built on — the same reason PaymentsFeedSource must not filter (#2479).
internal sealed class NotificationsFeedSource
{
    // #2835 — the notification TYPES the product actually dispatches (NotificationTaxonomy.RegisteredKeys)
    // carry human labels in SharedResource `Notifications.Type.*` — the SAME vocabulary the preferences
    // surface shows, so the cell and the settings row never name one notification two different ways. The
    // admin send FORM keys (telegram.*) live in a separate table (NotificationTemplates.All) and are tried
    // next; a key in neither is still never shown raw (§8 forbids a dotted key reaching the UI).
    private static readonly IReadOnlyDictionary<string, string> DispatchedTypeLabelKeys =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["collaboration.invited"] = "Notifications.Type.CollaborationInvited",
            ["booking.confirmed"] = "Notifications.Type.BookingConfirmed",
            ["telegram.waitlist.promoted"] = "Notifications.Type.WaitlistPromoted",
        };

    private readonly INotificationsAdminClient _notifications;
    private readonly IStringLocalizer<PublicResource> _localizer;
    private readonly IStringLocalizer<AdminResource> _adminLocalizer;
    private readonly IStringLocalizer<SharedResource> _shared;

    public NotificationsFeedSource(
        INotificationsAdminClient notifications,
        IStringLocalizer<PublicResource> localizer,
        IStringLocalizer<AdminResource> adminLocalizer,
        IStringLocalizer<SharedResource> shared)
    {
        _notifications = notifications;
        _localizer = localizer;
        _adminLocalizer = adminLocalizer;
        _shared = shared;
    }

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var notifications = await _notifications
            .GetInWindowAsync(tenantId.Value, from, to, cancellationToken).ConfigureAwait(false);

        return notifications
            .Select(n => (IEventFeedItem)new NotificationFeedItem(
                n,
                TemplateLabel(n.TemplateKey),
                Localize($"NotificationStatus.{n.Status}", n.Status),
                // #2835 — §8 forbids a raw GUID reaching the UI. A recipient the client could resolve (a
                // client via CRM, an actor via their practitioner profile) carries a real name; one it could
                // not resolve gets a generic label, NEVER the raw `actor:<guid>` / `client:<guid>` ref.
                n.RecipientDisplayName ?? _shared["Notifications.RecipientUnknown"].Value))
            .ToList();
    }

    // #2835 — a notification's human label, resolved so a raw dotted key NEVER reaches the UI (§8). The
    // dispatched types map to the shared `Notifications.Type.*` vocabulary; the admin send-form keys map
    // through NotificationTemplateDescriptor; anything else degrades to a generic title, not its raw key.
    private string TemplateLabel(string templateKey)
    {
        if (DispatchedTypeLabelKeys.TryGetValue(templateKey, out var sharedKey))
            return _shared[sharedKey].Value;

        var descriptor = NotificationTemplates.All.FirstOrDefault(t => t.Key == templateKey);
        if (descriptor is not null)
            return _adminLocalizer[descriptor.LabelKey].Value;

        return _shared["Notifications.GenericTitle"].Value;
    }

    // An unmapped key falls back to itself rather than to an empty row — a new status shipping before its
    // resource string should look untranslated, not invisible.
    private string Localize(string key, string fallback)
    {
        var localized = _localizer[key];
        return localized.ResourceNotFound ? fallback : localized.Value;
    }
}
