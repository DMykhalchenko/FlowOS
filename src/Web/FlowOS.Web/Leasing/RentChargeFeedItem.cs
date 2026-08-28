// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Monetary;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Leasing;

// #4642 — a rent receivable as a feed row in the landlord's «Оплати» cell, merged alongside PaymentFeedItem
// and DebtFeedItem the same way #3478 merged debts: money the studio is owed belongs in the one list of
// what needs attention, not a second place to look. Its own kind rather than a DebtFeedItem, because a
// debt is a client's unpaid ORDER and this is a teacher's rent OBLIGATION — different subjects, different
// next-move (settle/waive here, record there), the same §6b family rule that gave DebtDetail its own sheet.
public sealed record RentChargeFeedItem(RentChargeDto Charge) : IEventFeedItem
{
    public bool IsDue => string.Equals(Charge.Status, "Due", StringComparison.Ordinal);

    Guid IFeedItem.Id => Charge.Id;
    string IFeedItem.Title => RentChargeStateFormatter.Description(Charge);
    DateTimeOffset IFeedItem.FeedTime => Charge.RecordedAt;
    string? IFeedItem.AccentElement => null;
    FeedItemKind IFeedItem.Kind => FeedItemKind.Payment;
    DateTimeOffset IEventFeedItem.StartUtc => Charge.RecordedAt;
    DateTimeOffset IEventFeedItem.EndUtc => Charge.RecordedAt;
    string? IEventFeedItem.InstructorName => null;
    string? IEventFeedItem.InstructorPhotoUrl => null;
    string? IEventFeedItem.StudioPhotoUrl => null;

    // The row's context eyebrow names the PAYER — an entity name, unlike DebtFeedItem's status word — so
    // the landlord sees whose rent this is at a glance.
    string IEventFeedItem.StudioName => string.IsNullOrEmpty(Charge.PayerDisplayName)
        ? RentChargeStateFormatter.PayerFallback()
        : Charge.PayerDisplayName;

    string? IEventFeedItem.Location => Money.FromKopecks(Charge.AmountKopecks).ToDisplay();

    int IEventFeedItem.CapacityTotal => 0;
    int? IEventFeedItem.CapacityBooked => null;
    Guid? IEventFeedItem.BookingId => null;
}
