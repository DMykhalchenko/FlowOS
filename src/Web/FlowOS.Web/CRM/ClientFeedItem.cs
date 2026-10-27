// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.CRM;

// Adapts a client to IEventFeedItem for the «Клієнти» cell (#2540, epic #2473).
//
// The row's time IS the relationship's beginning (`RelationshipStartedAt`, #2542) — the only honest axis a
// client has, and the one the aggregate lacked entirely until that change, which is precisely why this
// roster could not be a feed before. The essence line is the PERSON; the context line is where the
// relationship stands (active / inactive) — status marks the row, it does not decide which rows exist.
public sealed record ClientFeedItem(ClientDto Client, string DisplayName, string ContextLine, string? FaceRef = null, ClientVisitSummary? Visits = null, ClientSegment? Segment = null,
    ClientMembershipSummary? Membership = null, bool IsNewRelationship = false, ClientAwaitingPayment? Awaiting = null) : IEventFeedItem
{
    Guid IFeedItem.Id => Client.Id;
    string IFeedItem.Title => DisplayName;
    DateTimeOffset IFeedItem.FeedTime => Client.RelationshipStartedAt;
    string? IFeedItem.AccentElement => null;
    bool IEventFeedItem.HasDiscipline => false;
    FeedItemKind IFeedItem.Kind => FeedItemKind.Student;

    DateTimeOffset IEventFeedItem.StartUtc => Client.RelationshipStartedAt;
    DateTimeOffset IEventFeedItem.EndUtc => Client.RelationshipStartedAt;
    string? IEventFeedItem.InstructorName => null;

    // #5698 — the row's subject IS the client, so their own face (Client.LinkedActorId, resolved by
    // ClientsFeedSource) belongs in the slot FlowCard already draws for a person — batched, not per row.
    string? IEventFeedItem.InstructorPhotoUrl => FaceRef;
    string IEventFeedItem.StudioName => ContextLine;
    string? IEventFeedItem.Location => null;

    // #4046 / DEC-081 — ContextLine carries the relationship's STATE (active / inactive), not a name;
    // found in review as a seventh projection with the same shape as the six named in the DEC.
    bool IEventFeedItem.StudioNameIsEntityName => false;
    int IEventFeedItem.CapacityTotal => 0;
    int? IEventFeedItem.CapacityBooked => null;
    Guid? IEventFeedItem.BookingId => null;
}
