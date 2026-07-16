using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.Events;
using FlowOS.Modules.Notifications.Domain.Taxonomy;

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

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();
    public void ClearDomainEvents() => _domainEvents.Clear();

    // Required by EF Core.
    private TenantNotificationDefaults() { }

    private TenantNotificationDefaults(TenantId tenantId, bool operationalEnabled)
    {
        TenantId = tenantId;
        OperationalEnabled = operationalEnabled;
    }

    public static TenantNotificationDefaults Create(TenantId tenantId, bool operationalEnabled)
    {
        var defaults = new TenantNotificationDefaults(tenantId, operationalEnabled);
        defaults.AddDomainEvent(new TenantNotificationDefaultsUpdated(tenantId, operationalEnabled));
        return defaults;
    }

    public void SetOperationalEnabled(bool operationalEnabled)
    {
        OperationalEnabled = operationalEnabled;
        AddDomainEvent(new TenantNotificationDefaultsUpdated(TenantId, operationalEnabled));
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

    private void AddDomainEvent(object domainEvent) => _domainEvents.Add(domainEvent);
}
