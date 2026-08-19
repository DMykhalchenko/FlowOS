// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.Events;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Domain.Aggregates;

// A studio's DEFAULT for the notifications IT sends (#2863, blueprint §Tenant-Level Defaults).
//
// The per-person preferences (PlatformNotificationPreference / NotificationPreference) answer "does THIS
// recipient want this?"; this answers the prior question "what is on by default for a recipient who has
// expressed no preference?" — set once by the studio (StudioOwner/Admin) for the tenant it owns. It is the
// tenant dimension the deleted #2799 admin matrix used to carry, rebuilt on the taxonomy (#2859).
//
// Keyed by TenantId directly: there is exactly one defaults row per tenant, so a surrogate id would only add
// a uniqueness index. `ITenantOwned` makes the scope a hard invariant — a studio's default can only ever
// govern its own recipients, never cross-tenant.
//
// The taxonomy rules are NOT tenant-overridable, and the aggregate enforces that rather than trusting the
// caller (INV #2859): a Transactional receipt is always-on (a studio cannot mute a person's own booking
// confirmation), and Marketing stays opt-IN only (a studio cannot flip its recipients into promos by
// default). The one axis a studio actually controls is whether Operational signals are on by default.
public sealed class TenantNotificationDefaults : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public TenantId TenantId { get; private set; }

    // The tenant's default for opt-out-able Operational notifications: on unless the studio turns it off.
    public bool OperationalEnabled { get; private set; } = true;

    // #2895 — the tenant's per-CHANNEL default: which delivery channels are on by default for a recipient who
    // has expressed no per-channel preference of their own. A SEPARATE axis from the category switch above —
    // a studio can mute a channel by default while a category stays on, and vice versa. Both default ON, so a
    // tenant that never sets a channel default changes no delivery outcome (the prior behaviour was: every
    // channel on). Transactional never consults this axis (IsEnabledByDefault below) — a studio muting a
    // channel by default can no more silence a person's own receipt than mute the category could (INV #2859:
    // Transactional stays deliverable on at least one channel).
    public bool EmailEnabledByDefault { get; private set; } = true;
    public bool TelegramEnabledByDefault { get; private set; } = true;

    // #2896 — the tenant's DEFAULT quiet-hours window: a local-time span inherited by a recipient who set no
    // personal PlatformQuietHours of their own. Off by default (a studio configures none); the parts are stored
    // even while disabled (like PlatformQuietHours) so they stay meaningful the moment it is re-enabled.
    // Critical notifications bypass quiet hours entirely (QuietHoursPolicy), so this never holds an urgent one.
    public bool QuietHoursEnabled { get; private set; }
    public TimeOnly QuietHoursStart { get; private set; } = new(22, 0);
    public TimeOnly QuietHoursEnd { get; private set; } = new(7, 0);
    public string QuietHoursTimeZoneId { get; private set; } = "UTC";

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();
    public void ClearDomainEvents() => _domainEvents.Clear();

    // Required by EF Core.
    private TenantNotificationDefaults() { }

    private TenantNotificationDefaults(
        TenantId tenantId, bool operationalEnabled, bool emailEnabledByDefault, bool telegramEnabledByDefault)
    {
        TenantId = tenantId;
        OperationalEnabled = operationalEnabled;
        EmailEnabledByDefault = emailEnabledByDefault;
        TelegramEnabledByDefault = telegramEnabledByDefault;
    }

    public static TenantNotificationDefaults Create(
        TenantId tenantId, bool operationalEnabled, bool emailEnabledByDefault, bool telegramEnabledByDefault)
    {
        var defaults = new TenantNotificationDefaults(
            tenantId, operationalEnabled, emailEnabledByDefault, telegramEnabledByDefault);
        defaults.AddDomainEvent(new TenantNotificationDefaultsUpdated(
            tenantId, operationalEnabled, emailEnabledByDefault, telegramEnabledByDefault));
        return defaults;
    }

    // A single mutation for the whole defaults object — the admin surface saves category and channel axes
    // together, so one setter and one event carry the full state rather than an event per toggled field.
    public void Update(bool operationalEnabled, bool emailEnabledByDefault, bool telegramEnabledByDefault)
    {
        OperationalEnabled = operationalEnabled;
        EmailEnabledByDefault = emailEnabledByDefault;
        TelegramEnabledByDefault = telegramEnabledByDefault;
        AddDomainEvent(new TenantNotificationDefaultsUpdated(
            TenantId, operationalEnabled, emailEnabledByDefault, telegramEnabledByDefault));
    }

    // The tenant baseline for a notification of this classification, consulted only when the recipient has
    // expressed no preference of their own. Enforces the non-overridable taxonomy rules: Transactional is
    // always on, Marketing is off (opt-in only, never defaulted on), Operational follows the studio's switch.
    public bool IsEnabledByDefault(NotificationClassification classification) => classification.Category switch
    {
        NotificationCategory.Transactional => true,
        NotificationCategory.Marketing => false,
        _ => OperationalEnabled,
    };

    // The tenant's channel-axis baseline (#2895): is this delivery channel on by default? Consulted (ANDed
    // with IsEnabledByDefault) only for an opt-outable notification whose recipient set no per-channel
    // preference — Transactional bypasses this entirely at the delivery gate, never reaching here. Channels
    // the studio does not control (Messenger, any future channel) stay on by default, exactly as before this
    // axis existed.
    public bool IsChannelEnabledByDefault(NotificationChannel channel) => channel switch
    {
        NotificationChannel.Email => EmailEnabledByDefault,
        NotificationChannel.Telegram => TelegramEnabledByDefault,
        _ => true,
    };

    // The default quiet-hours window to inherit for deferral (#2896) — null when the studio set none or turned
    // it off, so QuietHoursPolicy never defers on the tenant's behalf. Mirrors PlatformQuietHours.ActiveWindow.
    public QuietHoursWindow? DefaultQuietHoursWindow =>
        QuietHoursEnabled ? QuietHoursWindow.Create(QuietHoursStart, QuietHoursEnd, QuietHoursTimeZoneId) : null;

    // Sets the tenant's default quiet-hours window (#2896). Validated even when disabled, so a stored value is
    // always a valid window the moment it is re-enabled (QuietHoursWindow.Create guards the tz and empty span).
    // A separate mutation from Update: the window is a distinct multi-field concern saved on its own.
    public void SetDefaultQuietHours(bool enabled, TimeOnly start, TimeOnly end, string timeZoneId)
    {
        var window = QuietHoursWindow.Create(start, end, timeZoneId);
        QuietHoursEnabled = enabled;
        QuietHoursStart = window.Start;
        QuietHoursEnd = window.End;
        QuietHoursTimeZoneId = window.TimeZoneId;
        AddDomainEvent(new TenantDefaultQuietHoursUpdated(TenantId, enabled, start, end, timeZoneId));
    }

    private void AddDomainEvent(object domainEvent) => _domainEvents.Add(domainEvent);
}
