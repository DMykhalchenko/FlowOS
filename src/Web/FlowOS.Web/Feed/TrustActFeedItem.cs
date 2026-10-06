// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Feed;

// A row of the «Історія актів» sub-view of «Довіра» (#6948): one act that moved the owner's trust. The act
// type arrives already localized (#4498) and the direction as a word — the raw EffectiveDelta is never
// rendered. An act is a fact with one instant (like an achievement), so it sits on the dated axis.
public sealed record TrustActFeedItem(TrustLedgerEntryDto Entry, string ActLabel, TrustDirection Direction, string DirectionWord) : IEventFeedItem
{
    Guid IFeedItem.Id => Entry.Id;
    string IFeedItem.Title => ActLabel;
    DateTimeOffset IFeedItem.FeedTime => Entry.OccurredAt;
    string? IFeedItem.AccentElement => null;
    FeedItemKind IFeedItem.Kind => FeedItemKind.Other;

    DateTimeOffset IEventFeedItem.StartUtc => Entry.OccurredAt;
    DateTimeOffset IEventFeedItem.EndUtc => Entry.OccurredAt;

    bool IEventFeedItem.HasDiscipline => false;
    string? IEventFeedItem.InstructorName => null;
    string? IEventFeedItem.InstructorPhotoUrl => null;
    string IEventFeedItem.StudioName => string.Empty;
    bool IEventFeedItem.StudioNameIsEntityName => false;

    string? IEventFeedItem.Location => null;
    string IEventFeedItem.MetaIcon => "trust";

    string? IEventFeedItem.StatusSuffix => DirectionWord;
    FeedStatusTone IEventFeedItem.StatusTone => TrustFeedTone.Of(Direction);

    int IEventFeedItem.CapacityTotal => 0;
    int? IEventFeedItem.CapacityBooked => null;
    Guid? IEventFeedItem.BookingId => null;
}
