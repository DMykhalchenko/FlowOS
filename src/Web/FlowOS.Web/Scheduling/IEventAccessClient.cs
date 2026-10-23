// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Web.Scheduling;

// DEC-377 / #8350 — what one person may see and do of one occurrence: the stored relation (PersonOccurrenceReader.GetOneAsync) put through EventAccess.
// A Web-layer client, so it opens its own scope per call (ADR-0014): the detail asks it while other components read the circuit's DbContext.
public interface IEventAccessClient
{
    Task<EventAccessResult> GetAsync(PlatformActorId actor, Guid slotId, CancellationToken cancellationToken);
}

// `Roles` is what the person is to the occurrence (None = nothing — `View` is then Hidden); `View` is what EventAccess lets those relations see.
public sealed record EventAccessResult(PersonOccurrenceRoles Roles, EventView View)
{
    public static readonly EventAccessResult Nothing = new(PersonOccurrenceRoles.None, EventView.Hidden);

    public bool FollowsOnly => Roles == PersonOccurrenceRoles.Following && View.Visible;

    // Board EventOwnerLeads: the person leads the class AND owns the space it is held in — the leader's set united with the space's, and nothing else (a booking of their own is EventOwnerBooked).
    // Board EventOwnerBooked: she owns the space and does NOT lead the class — someone else does. Whether she is also booked is the detail's own read (her booking), not the stored relation,
    // which the outbox writes after the booking and which a moment later still says «only the space».
    public bool OwnsSpaceNotLeading => Roles.HasFlag(PersonOccurrenceRoles.OwnSpace) && !Roles.HasFlag(PersonOccurrenceRoles.Teaching) && !Roles.HasFlag(PersonOccurrenceRoles.Following) && View.Visible;

    public bool LeadsOwnClass => Roles == (PersonOccurrenceRoles.Teaching | PersonOccurrenceRoles.OwnSpace) && View.Visible;
}
