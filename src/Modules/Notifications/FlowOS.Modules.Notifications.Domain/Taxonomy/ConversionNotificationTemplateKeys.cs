// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Domain.Taxonomy;

// #3922 — the locale-density conversion lead (#2635/#3727), told to whoever currently holds a platform
// admin role. Lives in Domain for the same reason PrivacyNotificationTemplateKeys does: the classification
// catalog (NotificationTaxonomy) and the Web handler that dispatches it share one string and cannot drift
// onto different ones, and an unregistered key fails silently rather than loudly (Operational/Normal plus a
// generic in-app title).
public static class ConversionNotificationTemplateKeys
{
    public const string LeadCaptured = "platform.conversion_lead_captured";
}
