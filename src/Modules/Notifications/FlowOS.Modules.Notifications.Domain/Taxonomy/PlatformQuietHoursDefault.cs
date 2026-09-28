// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Domain.Taxonomy;

// DEC-005 ("Current Direction: B" — default quiet-hours with tenant override), reconciled by #6507: the
// resolution chain in RequestNotificationHandler.ResolveDeferralAsync used to bottom out at NO window
// (Option A, what had actually shipped) whenever neither the recipient nor their sending tenant had
// configured one — so a Normal-priority reminder could fire at any hour by simple absence of
// configuration. This is the PLATFORM FLOOR under that chain: the last fallback, consulted only when
// both the person's own PlatformQuietHours row and the tenant's TenantNotificationDefaults row are
// silent. A person or a studio that HAS configured a window (even one that is OFF) is never routed
// here — that is a choice, and a choice is not overridden by a default (see the "row existence, not
// window" comments on RequestNotificationHandler.ResolveDeferralAsync and
// TenantNotificationDefaults.DefaultQuietHoursWindow).
//
// The window itself (22:00-07:00) matches the literal already used as TenantNotificationDefaults' own
// unset-field default (QuietHoursStart/QuietHoursEnd) — this is not a new number, just the first place
// it was ever actually applied. UTC rather than a specific studio's zone: Notifications must not
// reference Platform/Tenant to read a tenant's TimeZoneId (module boundary), and this floor applies
// before any tenant-specific configuration exists at all.
public static class PlatformQuietHoursDefault
{
    public static readonly QuietHoursWindow Window =
        QuietHoursWindow.Create(new TimeOnly(22, 0), new TimeOnly(7, 0), "UTC");
}
