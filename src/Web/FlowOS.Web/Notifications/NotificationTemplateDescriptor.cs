namespace FlowOS.Web.Notifications;

// Curated UI descriptor for a manually-triggerable notification template.
// Defined here as a Web-layer concern; keys match what the Telegram module dispatches.
public sealed record NotificationTemplateDescriptor(
    string Key,
    string Label,
    bool RequiresCorrelationKey,
    string CorrelationKeyLabel = "Correlation key",
    string CorrelationKeyPlaceholder = "");

public static class NotificationTemplates
{
    public static readonly IReadOnlyList<NotificationTemplateDescriptor> All =
    [
        new("telegram.booking.confirmed",     "Booking — Confirmed",     RequiresCorrelationKey: true,  "Booking reference", "booking:…"),
        new("telegram.booking.cancelled",     "Booking — Cancelled",     RequiresCorrelationKey: true,  "Booking reference", "booking:…"),
        new("telegram.booking.upcoming_list", "Booking — Upcoming list", RequiresCorrelationKey: false),
        new("telegram.booking.no_upcoming",   "Booking — No upcoming",   RequiresCorrelationKey: false),
        new("telegram.schedule.upcoming_slots", "Schedule — Upcoming slots", RequiresCorrelationKey: false),
        new("telegram.schedule.no_slots",     "Schedule — No slots",     RequiresCorrelationKey: false),
    ];
}
