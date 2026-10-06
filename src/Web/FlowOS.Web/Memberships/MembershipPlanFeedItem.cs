// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Localization;
using FlowOS.Web.Payments;

namespace FlowOS.Web.Memberships;

// Adapts a MembershipPlan to IEventFeedItem for FlowCard rendering in the «Види абонементів» cell (#3731).
//
// Same shape as the retired «Товари» catalogue (#2512; retired as a feed cell by #6956) — a plan carries
// no timestamp anywhere (Name, VisitCount,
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

    // Context = the sale status (blank when on sale — an active plan needs no label); detail = what the
    // plan actually offers, mirroring how the retired «Товари» rows read "price · availability".
    string IEventFeedItem.StudioName => Plan.IsActive ? string.Empty : StatusLabel;

    // #4046 / DEC-081 — StatusLabel is a STATE («Знято з продажу»), not the plan's name; the accent
    // letter must not spell it. Every withdrawn plan otherwise renders the same letter.
    bool IEventFeedItem.StudioNameIsEntityName => false;

    // #4023 — the price is written the way the STOREFRONT writes it («2400 ₴»), not Money.ToDisplay's
    // «2400.00 UAH». A membership plan is the one catalogue object that renders on both sides of the wall:
    // the operator prices it here and the visitor reads it on /s/{slug} and /s/{slug}/buy/{planId}, so two
    // spellings of one number are two prices to anyone comparing the screens — which is exactly what the
    // operator does after authoring a plan. The four sibling money projections (payments, debts, orders,
    // products) have no public twin to disagree with and are deliberately left on ToDisplay.
    string? IEventFeedItem.Location =>
        $"{(Plan.IsUnlimited ? "∞" : Plan.VisitCount.ToString())} · {string.Format(CultureInfo.CurrentCulture, AdminText.Get("MembershipPlan.ValidityDays"), Plan.ValidityDays)} · {PublicPriceDisplay.Format(Plan.PriceKopecks)}";

    // #4023 — a membership card, not a location pin: the detail line above is visits · validity · price,
    // and the plan has no place at all.
    string IEventFeedItem.MetaIcon => "membership";

    int IEventFeedItem.CapacityTotal => 0;
    int? IEventFeedItem.CapacityBooked => null;
    Guid? IEventFeedItem.BookingId => null;
}
