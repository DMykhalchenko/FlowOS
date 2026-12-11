// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Memberships;

namespace FlowOS.Web.Payments;

/// <summary>
/// #12666 (owner 11.12, «без ордера, варіант c»; board TeacherPaymentsSale) — a teacher's sale of their own abonement that waits for the money, as a row of their «Оплати».
/// Its own kind, never a <see cref="PaymentFeedItem"/>: nothing was paid yet, and no order or payment exists behind it. It stands under «Потребує дії» with «Прийняти»;
/// the row is the student's name and the price, as the board draws it.
/// </summary>
public sealed record TeacherSaleFeedItem(TeacherSaleRow Row) : IEventFeedItem
{
    Guid IFeedItem.Id => Row.Sale.Id;
    string IFeedItem.Title => AdminMoneyDisplay.Format(Row.Sale.PriceKopecks);
    bool IEventFeedItem.EssenceIsFigure => true;
    DateTimeOffset IFeedItem.FeedTime => Row.Sale.SoldAt;
    string? IFeedItem.AccentElement => null;
    FeedItemKind IFeedItem.Kind => FeedItemKind.Payment;
    DateTimeOffset IEventFeedItem.StartUtc => Row.Sale.SoldAt;
    DateTimeOffset IEventFeedItem.EndUtc => Row.Sale.SoldAt;
    string? IEventFeedItem.InstructorName => null;

    // No face, as its Payment / Debt / Credit siblings in the same list: the row's subject is the sale, not the person.
    string? IEventFeedItem.InstructorPhotoUrl => null;

    string IEventFeedItem.StudioName => Row.Sale.PlanName;
    bool IEventFeedItem.EyebrowIsRowData => true;
    bool IEventFeedItem.StudioNameIsEntityName => true;

    ListRowFacts? IEventFeedItem.ListRow => new(
        Row.StudentName is { Length: > 0 } name ? name : Row.Sale.PlanName,
        Row.StudentName is { Length: > 0 } ? Row.Sale.PlanName : null,
        AdminMoneyDisplay.Format(Row.Sale.PriceKopecks),
        FeedRowAction.Accept);

    string? IEventFeedItem.StatusSuffix => null;
    FeedStatusTone IEventFeedItem.StatusTone => FeedStatusTone.Warning;
    string? IEventFeedItem.Location => null;
    string IEventFeedItem.MetaIcon => "payment";

    int IEventFeedItem.CapacityTotal => 0;
    int? IEventFeedItem.CapacityBooked => null;
    Guid? IEventFeedItem.BookingId => null;
}
