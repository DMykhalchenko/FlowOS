using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Notifications;

/// Resolves a notification's template key to its HUMAN label, so a raw dotted key never reaches the UI
/// (page-canon §8). Single source of truth shared by the «Сповіщення» feed cell (NotificationsFeedSource,
/// #2835) and the personal inbox (NotificationsPage, #2907) — before this, the cell resolved a human label
/// while the inbox title-cased the raw key («booking.confirmed» → «Booking · Confirmed»), naming one
/// notification two different ways and leaking a dotted key to the user.
///
/// Three tiers, matching #2835: the types the product actually dispatches map to the shared
/// `Notifications.Type.*` vocabulary (the SAME names the preferences surface shows); the admin send-form
/// keys (telegram.*) map through NotificationTemplateDescriptor; anything else degrades to a generic title,
/// never its raw key.
internal interface INotificationLabelResolver
{
    string Label(string templateKey);
}

internal sealed class NotificationLabelResolver : INotificationLabelResolver
{
    private static readonly IReadOnlyDictionary<string, string> DispatchedTypeLabelKeys =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["collaboration.invited"] = "Notifications.Type.CollaborationInvited",
            ["booking.confirmed"] = "Notifications.Type.BookingConfirmed",
            ["telegram.waitlist.promoted"] = "Notifications.Type.WaitlistPromoted",
            ["attendance.class.closed"] = "Notifications.Type.ClassClosed",

            // #2876 — first-run nudge labels. The card renders only this label (no body), so each reads as
            // the action to take. host/teacher create-class share one label (same step, different facet).
            [NudgeTemplateKeys.StudentCompleteProfile] = "Notifications.Nudge.CompleteProfile",
            [NudgeTemplateKeys.StudentFindClass] = "Notifications.Nudge.FindClass",
            [NudgeTemplateKeys.TeacherSetDisciplines] = "Notifications.Nudge.SetDisciplines",
            [NudgeTemplateKeys.TeacherCreateClass] = "Notifications.Nudge.CreateClass",
            [NudgeTemplateKeys.HostCreateClass] = "Notifications.Nudge.CreateClass",
            [NudgeTemplateKeys.HostInviteClients] = "Notifications.Nudge.InviteClients",
        };

    private readonly IStringLocalizer<SharedResource> _shared;
    private readonly IStringLocalizer<AdminResource> _admin;

    public NotificationLabelResolver(
        IStringLocalizer<SharedResource> shared,
        IStringLocalizer<AdminResource> admin)
    {
        _shared = shared;
        _admin = admin;
    }

    public string Label(string templateKey)
    {
        if (string.IsNullOrWhiteSpace(templateKey))
            return _shared["Notifications.GenericTitle"].Value;

        if (DispatchedTypeLabelKeys.TryGetValue(templateKey, out var sharedKey))
            return _shared[sharedKey].Value;

        var descriptor = NotificationTemplates.All.FirstOrDefault(t => t.Key == templateKey);
        if (descriptor is not null)
            return _admin[descriptor.LabelKey].Value;

        return _shared["Notifications.GenericTitle"].Value;
    }
}
