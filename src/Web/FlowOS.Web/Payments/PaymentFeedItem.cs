// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Monetary;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Payments;

// Adapts PaymentDto to IEventFeedItem for FlowCard rendering — the admin payment list and the
// Стрічка «Оплати» feed group (#2434) both reuse this.
// StudioName carries the payment status, localized via PaymentStatusFormatter (#2440 — was a raw
// enum-serialized string leaking to the UI); Location carries the formatted amount.
// EndUtc = CompletedAt when successful, FailedAt when failed, CreatedAt otherwise.
public sealed record PaymentFeedItem(PaymentDto Payment) : IEventFeedItem
{
    Guid IFeedItem.Id => Payment.Id;
    string IFeedItem.Title => PaymentDescriptionFormatter.Localize(Payment.Description);
    DateTimeOffset IFeedItem.FeedTime => Payment.CreatedAt;
    string? IFeedItem.AccentElement => null;
    FeedItemKind IFeedItem.Kind => FeedItemKind.Payment;
    DateTimeOffset IEventFeedItem.StartUtc => Payment.CreatedAt;
    DateTimeOffset IEventFeedItem.EndUtc => Payment.CompletedAt ?? Payment.FailedAt ?? Payment.CreatedAt;
    string? IEventFeedItem.InstructorName => null;
    string? IEventFeedItem.InstructorPhotoUrl => null;
    string? IEventFeedItem.StudioPhotoUrl => null;
    string IEventFeedItem.StudioName => PaymentStatusFormatter.Localize(Payment.Status);
    string? IEventFeedItem.Location => Money.FromKopecks(Payment.AmountKopecks).ToDisplay();

    // #4046 / DEC-081 — StudioName carries the payment's STATE, not a name; the accent letter must fall
    // through to the essence instead of spelling the status.
    bool IEventFeedItem.StudioNameIsEntityName => false;

    // #5626 — EndUtc above is always in the past once a payment exists (CompletedAt/FailedAt/CreatedAt);
    // the past mark («Відбулося») would otherwise stack under StudioName's own status word for every row.
    bool IEventFeedItem.ShowPastMark => false;
    int IEventFeedItem.CapacityTotal => 0;
    int? IEventFeedItem.CapacityBooked => null;
    Guid? IEventFeedItem.BookingId => null;
}
