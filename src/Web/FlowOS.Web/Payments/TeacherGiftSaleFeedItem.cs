// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Memberships;

namespace FlowOS.Web.Payments;

/// <summary>
/// #12603 (D52-X88; board TeacherPaymentsGift) — a gift of the teacher's plan that waits for the money, as a row under «Потребує дії» of their «Оплати»:
/// «Підтвердити оплату подарунка · 1 400 ₴», then who buys and what for whom. Nothing was paid yet, so it is no <see cref="PaymentFeedItem"/>.
/// The two texts are made by the feed source, which has the localizer.
/// </summary>
public sealed record TeacherGiftSaleFeedItem(TeacherGiftSaleRow Row, string Ask, string Summary) : IEventFeedItem
{
    Guid IFeedItem.Id => Row.Order.Id;
    string IFeedItem.Title => Ask;
    DateTimeOffset IFeedItem.FeedTime => Row.Order.OrderedAt;
    string? IFeedItem.AccentElement => null;
    FeedItemKind IFeedItem.Kind => FeedItemKind.Payment;
    DateTimeOffset IEventFeedItem.StartUtc => Row.Order.OrderedAt;
    DateTimeOffset IEventFeedItem.EndUtc => Row.Order.OrderedAt;
    string? IEventFeedItem.InstructorName => null;
    string? IEventFeedItem.InstructorPhotoUrl => null;
    string IEventFeedItem.StudioName => Row.Order.PlanName;
    bool IEventFeedItem.EyebrowIsRowData => true;
    bool IEventFeedItem.StudioNameIsEntityName => true;

    ListRowFacts? IEventFeedItem.ListRow => new(Ask, Summary, null, Asks: true);

    string? IEventFeedItem.StatusSuffix => null;
    FeedStatusTone IEventFeedItem.StatusTone => FeedStatusTone.Warning;
    string? IEventFeedItem.Location => null;
    string IEventFeedItem.MetaIcon => "payment";

    int IEventFeedItem.CapacityTotal => 0;
    int? IEventFeedItem.CapacityBooked => null;
    Guid? IEventFeedItem.BookingId => null;
}
