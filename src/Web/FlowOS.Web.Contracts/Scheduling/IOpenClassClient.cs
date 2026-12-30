// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Web.Scheduling;

/// <summary>#13836 — one class as a person who has not booked it sees it. Null when there is no such class or it is a draft.</summary>
public interface IOpenClassClient
{
    Task<OpenClassDto?> GetAsync(PlatformActorId actor, Guid slotId, CancellationToken cancellationToken);
}
