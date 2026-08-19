// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Notifications;

// Curated UI descriptor for a manually-triggerable notification template.
// Defined here as a Web-layer concern; keys match what the Telegram module dispatches.
// Label, CorrelationKeyLabelKey, and CorrelationKeyPlaceholderKey are AdminResource keys —
// pass them through IStringLocalizer<AdminResource> at the call site.
public sealed record NotificationTemplateDescriptor(
    string Key,
    string LabelKey,
    bool RequiresCorrelationKey,
    string CorrelationKeyLabelKey = "Notifications.CorrelationKey.Default",
    string? CorrelationKeyPlaceholderKey = null);

public static class NotificationTemplates
{
    public static readonly IReadOnlyList<NotificationTemplateDescriptor> All =
    [
        new("telegram.booking.confirmed",       "Notifications.Template.BookingConfirmed",     RequiresCorrelationKey: true,  "Notifications.CorrelationKey.BookingRef", "Notifications.CorrelationKey.BookingRefPlaceholder"),
        new("telegram.booking.cancelled",       "Notifications.Template.BookingCancelled",     RequiresCorrelationKey: true,  "Notifications.CorrelationKey.BookingRef", "Notifications.CorrelationKey.BookingRefPlaceholder"),
        new("telegram.waitlist.promoted",       "Notifications.Template.WaitlistPromoted",     RequiresCorrelationKey: true,  "Notifications.CorrelationKey.WaitlistRef", "Notifications.CorrelationKey.WaitlistRefPlaceholder"),
        new("telegram.booking.upcoming_list",   "Notifications.Template.BookingUpcomingList",  RequiresCorrelationKey: false),
        new("telegram.booking.no_upcoming",     "Notifications.Template.BookingNoUpcoming",    RequiresCorrelationKey: false),
        new("telegram.schedule.upcoming_slots", "Notifications.Template.ScheduleUpcomingSlots", RequiresCorrelationKey: false),
        new("telegram.schedule.no_slots",       "Notifications.Template.ScheduleNoSlots",      RequiresCorrelationKey: false),
    ];
}
