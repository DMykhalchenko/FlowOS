// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Feed;

// A row of the «Підсумок» sub-view of «Довіра» (#6948): the overall direction, or the direction for one
// counterpart role. Like a MembershipPlan it carries no instant, so HasTime is false and the row shows no
// clock; the direction is a WORD in the status slot, never a number (page-canon §5a), with the act count
// as the detail line. Self-only: built from the owner's own ledger and never reachable from another actor.
public sealed record TrustSummaryFeedItem(
    Guid RowId,
    string RowTitle,
    string? Context,
    TrustDirection Direction,
    string DirectionWord,
    string ActsLabel) : IEventFeedItem
{
    public static readonly Guid OverallId = new("7a1f0c3e-6948-4c1b-9d52-0b3e6f2a8d10");

    public bool IsOverall => RowId == OverallId;

    Guid IFeedItem.Id => RowId;
    string IFeedItem.Title => RowTitle;
    string? IFeedItem.AccentElement => null;
    FeedItemKind IFeedItem.Kind => FeedItemKind.Other;
    bool IFeedItem.HasTime => false;

    DateTimeOffset IFeedItem.FeedTime => DateTimeOffset.UnixEpoch;
    DateTimeOffset IEventFeedItem.StartUtc => DateTimeOffset.UnixEpoch;
    DateTimeOffset IEventFeedItem.EndUtc => DateTimeOffset.UnixEpoch;

    bool IEventFeedItem.HasDiscipline => false;
    string? IEventFeedItem.InstructorName => null;
    string? IEventFeedItem.InstructorPhotoUrl => null;

    string IEventFeedItem.StudioName => Context ?? string.Empty;
    bool IEventFeedItem.StudioNameIsEntityName => false;
    bool IEventFeedItem.EyebrowIsRowData => true;

    string? IEventFeedItem.Location => ActsLabel;
    string IEventFeedItem.MetaIcon => "trust";

    string? IEventFeedItem.StatusSuffix => DirectionWord;
    FeedStatusTone IEventFeedItem.StatusTone => TrustFeedTone.Of(Direction);

    int IEventFeedItem.CapacityTotal => 0;
    int? IEventFeedItem.CapacityBooked => null;
    Guid? IEventFeedItem.BookingId => null;
}
