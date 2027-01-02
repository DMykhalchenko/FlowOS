// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Booking;

namespace FlowOS.Web.Scheduling;

/// <summary>#13825 — the person's own booking of one class. Null when they hold none: a class that does not exist and a class of someone else's booking answer the same.</summary>
public interface IBookedClassClient
{
    Task<BookedClassDto?> GetAsync(PlatformActorId actor, Guid slotId, CancellationToken cancellationToken);

    /// <summary>#14101 — the person's note for the leader; an empty text removes it. False when the booking is not theirs or takes no note.</summary>
    Task<bool> SetNoteAsync(PlatformActorId actor, Guid slotId, string note, CancellationToken cancellationToken);

    /// <summary>#14101 — the classes of the same space with a free place the booking can be moved to. Empty when it cannot be moved.</summary>
    Task<IReadOnlyList<BookingMoveTarget>> GetMoveTargetsAsync(PlatformActorId actor, Guid slotId, CancellationToken cancellationToken);

    /// <summary>#14101 — moves the person's booking to another class of the same space. NotFound when there is no booking to move or the class is not one it can be moved to.</summary>
    Task<RescheduleOutcome> MoveAsync(PlatformActorId actor, Guid slotId, Guid toSlotId, CancellationToken cancellationToken);
}
