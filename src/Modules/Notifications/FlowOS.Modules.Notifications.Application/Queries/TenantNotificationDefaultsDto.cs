using FlowOS.Modules.Notifications.Domain.Aggregates;

namespace FlowOS.Modules.Notifications.Application.Queries;

// The read shape of a tenant's notification defaults for the admin settings surface. A tenant that has never
// set its defaults reads the effective baseline (Operational on), so the surface never shows an empty state.
public sealed record TenantNotificationDefaultsDto(bool OperationalEnabled)
{
    public static TenantNotificationDefaultsDto From(TenantNotificationDefaults defaults) =>
        new(defaults.OperationalEnabled);

    // The effective default when the tenant has no stored row — matches TenantNotificationDefaults' own
    // OperationalEnabled default so the surface and the delivery gate agree.
    public static TenantNotificationDefaultsDto Default { get; } = new(OperationalEnabled: true);
}
