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
    private readonly INotificationsAdminClient _notifications;
    private readonly IStringLocalizer<PublicResource> _localizer;
    private readonly IStringLocalizer<AdminResource> _adminLocalizer;

    public NotificationsFeedSource(
        INotificationsAdminClient notifications,
        IStringLocalizer<PublicResource> localizer,
        IStringLocalizer<AdminResource> adminLocalizer)
    {
        _notifications = notifications;
        _localizer = localizer;
        _adminLocalizer = adminLocalizer;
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
                // An unresolvable recipient keeps its raw typed ref rather than rendering an empty line:
                // better a technical string than a lie about who was contacted.
                n.RecipientDisplayName ?? n.RecipientRef))
            .ToList();
    }

    // The template's human label already exists — NotificationTemplateDescriptor carries an AdminResource
    // LabelKey, the same one the retired send form used. Reuse it rather than inventing a parallel key set:
    // a template known to the form but not to the cell would then read as a raw dotted key.
    private string TemplateLabel(string templateKey)
    {
        var descriptor = NotificationTemplates.All.FirstOrDefault(t => t.Key == templateKey);
        return descriptor is null ? templateKey : _adminLocalizer[descriptor.LabelKey].Value;
    }

    // An unmapped key falls back to itself rather than to an empty row — a new status shipping before its
    // resource string should look untranslated, not invisible.
    private string Localize(string key, string fallback)
    {
        var localized = _localizer[key];
        return localized.ResourceNotFound ? fallback : localized.Value;
    }
}
