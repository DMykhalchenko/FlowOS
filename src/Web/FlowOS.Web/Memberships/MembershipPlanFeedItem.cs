using FlowOS.BuildingBlocks.Domain.Monetary;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Memberships;

// Adapts a MembershipPlan to IEventFeedItem for FlowCard rendering in the «Тарифи» cell (#3731).
//
// Same shape as ProductFeedItem (#2512) — a plan carries no timestamp anywhere (Name, VisitCount,
// IsUnlimited, ValidityDays, PriceKopecks, IsActive), so HasTime is false and FlowCard renders no clock.
// The time members below still have to return SOMETHING (the interface demands it); nothing sorts or
// renders by them.
//
// What orders the cell instead is ATTENTION — a WITHDRAWN plan is the thing the operator has yet to deal
// with (re-activate it, or leave it retired on purpose), so it sits above «зараз», exactly as an
// out-of-stock product does.
public sealed record MembershipPlanFeedItem(MembershipPlanDto Plan, string StatusLabel) : IEventFeedItem
{
    public bool NeedsAttention => !Plan.IsActive;

    Guid IFeedItem.Id => Plan.Id;
    string IFeedItem.Title => Plan.Name;
    string? IFeedItem.AccentElement => null;
    FeedItemKind IFeedItem.Kind => FeedItemKind.Other;

    bool IFeedItem.HasTime => false;

    // Never rendered and never sorted on (HasTime is false) — a plan has no instant to report.
    DateTimeOffset IFeedItem.FeedTime => DateTimeOffset.UnixEpoch;
    DateTimeOffset IEventFeedItem.StartUtc => DateTimeOffset.UnixEpoch;
    DateTimeOffset IEventFeedItem.EndUtc => DateTimeOffset.UnixEpoch;

    string? IEventFeedItem.InstructorName => null;
    string? IEventFeedItem.InstructorPhotoUrl => null;
    string? IEventFeedItem.StudioPhotoUrl => null;

    // Context = the sale status (blank when on sale — an active plan needs no label); detail = what the
    // plan actually offers, mirroring how ProductFeedItem reads "price · availability".
    string IEventFeedItem.StudioName => Plan.IsActive ? string.Empty : StatusLabel;
    string? IEventFeedItem.Location =>
        $"{(Plan.IsUnlimited ? "∞" : Plan.VisitCount.ToString())} · {Plan.ValidityDays}д · {Money.FromKopecks(Plan.PriceKopecks).ToDisplay()}";

    int IEventFeedItem.CapacityTotal => 0;
    int? IEventFeedItem.CapacityBooked => null;
    Guid? IEventFeedItem.BookingId => null;
}
