// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Notifications;

// Adapts a notification request to IEventFeedItem for FlowCard rendering in the «Сповіщення» cell (#2514).
//
// A notification IS an event (it was requested at an instant), so unlike «Товари» it keeps its clock. What
// places it on the axis is its STATUS — the same law «Оплати» carries: a REQUESTED notification is one the
// studio still owes its client, so it sits above «зараз»; sent and failed are history below.
//
// TemplateLabel / StatusLabel / RecipientName arrive already resolved: neither the raw template key nor the
// enum-serialized status may reach the UI (the leak #2440 fixed for payment status), and a row that reads
// "client:8f3a…" names nobody.
public sealed record NotificationFeedItem(
    TenantNotificationView Notification,
    string TemplateLabel,
    string StatusLabel,
    string RecipientName,
    string? FaceRef = null) : IEventFeedItem
{
    public bool IsRequested => Notification.Status == nameof(Modules.Notifications.Domain.Entities.NotificationDeliveryStatus.Requested);

    Guid IFeedItem.Id => Notification.Id;
    string IFeedItem.Title => TemplateLabel;
    DateTimeOffset IFeedItem.FeedTime => Notification.RequestedAtUtc;
    string? IFeedItem.AccentElement => null;
    FeedItemKind IFeedItem.Kind => FeedItemKind.Other;

    DateTimeOffset IEventFeedItem.StartUtc => Notification.RequestedAtUtc;
    DateTimeOffset IEventFeedItem.EndUtc => Notification.RequestedAtUtc;
    string? IEventFeedItem.InstructorName => null;

    // #5698 — the row's subject is WHO it was for; their face (Notification.RecipientActorId, resolved
    // by NotificationsFeedSource) fills the person slot.
    string? IEventFeedItem.InstructorPhotoUrl => FaceRef;

    // Context slot = WHO it was for; detail slot = the delivery state and the channel it went out on.
    string IEventFeedItem.StudioName => RecipientName;
    string? IEventFeedItem.Location => $"{StatusLabel} · {Notification.Channel}";

    // #6323 — the detail line is not a place, so it is not drawn under a location pin.
    string IEventFeedItem.MetaIcon => "send";

    int IEventFeedItem.CapacityTotal => 0;
    int? IEventFeedItem.CapacityBooked => null;
    Guid? IEventFeedItem.BookingId => null;
}
