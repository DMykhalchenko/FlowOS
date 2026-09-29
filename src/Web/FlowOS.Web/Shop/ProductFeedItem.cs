// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Monetary;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Shop;

// Adapts a product to IEventFeedItem for FlowCard rendering in the «Товари» cell (#2512).
//
// This is the first item in the feed with NO TIME AT ALL — ProductDto carries a name, a category, a price,
// a stock count and an availability flag, and not one timestamp. HasTime is therefore false and FlowCard
// renders no clock: "03:39" on a T-shirt would be a fabrication, not a formatting detail. The time members
// below still have to return SOMETHING (the interface demands it), so they return a fixed epoch that is
// never read — nothing sorts or renders by it.
//
// What orders the cell instead is ATTENTION: a product that is out of stock or unavailable is the thing
// the operator has yet to deal with, so it sits above «зараз» (see FeedPage) — «Оплати»'s law, with stock
// playing the part status plays there.
public sealed record ProductFeedItem(ProductDto Product, string AvailabilityLabel) : IEventFeedItem
{
    public bool NeedsAttention => !Product.IsAvailable || Product.StockCount <= 0;

    Guid IFeedItem.Id => Product.Id;
    string IFeedItem.Title => Product.Name;
    string? IFeedItem.AccentElement => null;
    bool IEventFeedItem.HasDiscipline => false;
    FeedItemKind IFeedItem.Kind => FeedItemKind.Other;

    bool IFeedItem.HasTime => false;

    // Never rendered and never sorted on (HasTime is false) — a product has no instant to report.
    DateTimeOffset IFeedItem.FeedTime => DateTimeOffset.UnixEpoch;
    DateTimeOffset IEventFeedItem.StartUtc => DateTimeOffset.UnixEpoch;
    DateTimeOffset IEventFeedItem.EndUtc => DateTimeOffset.UnixEpoch;

    string? IEventFeedItem.InstructorName => null;
    string? IEventFeedItem.InstructorPhotoUrl => null;

    // The retired row read: category (context) · name (title) · price + stock/availability (detail).
    string IEventFeedItem.StudioName => Product.Category;
    string? IEventFeedItem.Location => $"{Money.FromKopecks(Product.PriceKopecks).ToDisplay()} · {AvailabilityLabel}";

    // #6323 — the detail line is not a place, so it is not drawn under a location pin.
    string IEventFeedItem.MetaIcon => "payment";

    int IEventFeedItem.CapacityTotal => 0;
    int? IEventFeedItem.CapacityBooked => null;
    Guid? IEventFeedItem.BookingId => null;
}
