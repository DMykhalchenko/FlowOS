// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Web.Booking;

// #6978 — the one door a meeting link is read through. A Web client (not a module handler) because the answer
// spans Scheduling (the class and its link) and Booking/CRM (is this person enrolled): neither may reference the
// other, so the host composes them — per operation, in a fresh scope (ADR-0014, the #2453 circuit-DbContext hazard).
public interface IOnlineJoinClient
{
    Task<OnlineJoinResult> GetAsync(Guid slotId, PlatformActorId viewer, CancellationToken cancellationToken);
}
