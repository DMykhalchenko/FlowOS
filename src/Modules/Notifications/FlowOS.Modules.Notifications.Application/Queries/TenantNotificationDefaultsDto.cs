// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.Aggregates;

namespace FlowOS.Modules.Notifications.Application.Queries;

// The read shape of a tenant's notification defaults for the admin settings surface. A tenant that has never
// set its defaults reads the effective baseline (Operational on), so the surface never shows an empty state.
public sealed record TenantNotificationDefaultsDto(
    bool OperationalEnabled,
    bool EmailEnabledByDefault,
    bool TelegramEnabledByDefault,
    bool QuietHoursEnabled,
    TimeOnly QuietHoursStart,
    TimeOnly QuietHoursEnd,
    string QuietHoursTimeZoneId)
{
    public static TenantNotificationDefaultsDto From(TenantNotificationDefaults defaults) =>
        new(defaults.OperationalEnabled, defaults.EmailEnabledByDefault, defaults.TelegramEnabledByDefault,
            defaults.QuietHoursEnabled, defaults.QuietHoursStart, defaults.QuietHoursEnd, defaults.QuietHoursTimeZoneId);

    // The effective default when the tenant has no stored row — matches TenantNotificationDefaults' own
    // property defaults so the surface and the delivery gate agree (all on; quiet hours off, night window).
    public static TenantNotificationDefaultsDto Default { get; } =
        new(OperationalEnabled: true, EmailEnabledByDefault: true, TelegramEnabledByDefault: true,
            QuietHoursEnabled: false, QuietHoursStart: new TimeOnly(22, 0), QuietHoursEnd: new TimeOnly(7, 0),
            QuietHoursTimeZoneId: "UTC");
}
