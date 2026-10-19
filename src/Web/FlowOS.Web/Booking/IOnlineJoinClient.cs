// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Web.Booking;

// #6978 — the one door a meeting link is read through. A Web client (not a module handler) because the answer
// spans Scheduling (the class and its link) and Booking/CRM (is this person enrolled): neither may reference the
// other, so the host composes them — per operation, in a fresh scope (ADR-0014, the #2453 circuit-DbContext hazard).
public interface IOnlineJoinClient
{
    Task<OnlineJoinResult> GetAsync(Guid slotId, PlatformActorId viewer, CancellationToken cancellationToken);

    // #7368 — the dock key's server step: the same read as GetAsync, but when the link is revealed to a
    // confirmed participant it records the join (publishing OnlineJoined) before the browser opens the link.
    Task<OnlineJoinResult> JoinAsync(Guid slotId, PlatformActorId viewer, CancellationToken cancellationToken);

    // #7376 (D17-O6) — the host screen «Іде зараз · онлайн»: how many confirmed participants are in the room, out of how many booked. Only the
    // class's host and instructor are told; anyone else, and a class that is not online, get null — the same one undifferentiated answer.
    Task<OnlineRoomView?> GetRoomAsync(Guid slotId, PlatformActorId viewer, CancellationToken cancellationToken);
}
