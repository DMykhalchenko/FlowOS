// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Gamification;

// Adapts a TenantAchievementView to IEventFeedItem for FlowCard rendering in the «Досягнення» cell
// (#2506). An unlock is a fact, not a commitment: it has one instant, so StartUtc == EndUtc == the
// unlock time, and the row carries no next-move (FeedPage gives it no OnOpen, so FlowCard renders it
// read-only — role="article", not clickable).
//
// TypeLabel arrives already localized: the raw AchievementType.ToString() ("FirstBooking") must never
// reach the UI — the same leak PaymentFeedItem's status had (#2440).
public sealed record AchievementFeedItem(TenantAchievementView Achievement, string TypeLabel, string UnknownClientLabel, string? FaceRef = null) : IEventFeedItem
{
    Guid IFeedItem.Id => Achievement.AchievementId;
    string IFeedItem.Title => TypeLabel;
    DateTimeOffset IFeedItem.FeedTime => Achievement.UnlockedAt;
    string? IFeedItem.AccentElement => null;
    bool IEventFeedItem.HasDiscipline => false;
    FeedItemKind IFeedItem.Kind => FeedItemKind.Achievement;

    DateTimeOffset IEventFeedItem.StartUtc => Achievement.UnlockedAt;
    DateTimeOffset IEventFeedItem.EndUtc => Achievement.UnlockedAt;
    string? IEventFeedItem.InstructorName => null;

    // #5698 — the row's subject is the CLIENT who earned it; their face (Achievement.ClientActorId,
    // resolved by AchievementsFeedSource) fills the person slot.
    string? IEventFeedItem.InstructorPhotoUrl => FaceRef;

    // The card's top line is WHO earned it — the question this cell exists to answer. A client deleted or
    // outside this tenant can't be resolved; say so rather than render an empty line.
    string IEventFeedItem.StudioName => string.IsNullOrWhiteSpace(Achievement.ClientDisplayName)
        ? UnknownClientLabel
        : Achievement.ClientDisplayName;

    string? IEventFeedItem.Location => null;
    int IEventFeedItem.CapacityTotal => 0;
    int? IEventFeedItem.CapacityBooked => null;
    Guid? IEventFeedItem.BookingId => null;
}
