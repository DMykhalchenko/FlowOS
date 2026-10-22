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
}
