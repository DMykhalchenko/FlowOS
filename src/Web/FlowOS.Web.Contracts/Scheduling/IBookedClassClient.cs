// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Web.Scheduling;

/// <summary>#13825 — the person's own booking of one class. Null when they hold none: a class that does not exist and a class of someone else's booking answer the same.</summary>
public interface IBookedClassClient
{
    Task<BookedClassDto?> GetAsync(PlatformActorId actor, Guid slotId, CancellationToken cancellationToken);
}
