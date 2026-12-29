// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Web.Booking;

// D52-X109 (#13771) — after a first booking with a teacher or in a space, what of the class is not saved yet.
public interface IAfterBookingClient
{
    /// <summary>The rows to ask about; empty when there is no question.</summary>
    Task<IReadOnlyList<AfterBookingRow>> GetMissingAsync(PlatformActorId actorId, Guid slotId, CancellationToken cancellationToken);

    /// <summary>The question was put: the same discipline, teacher and space are not asked about again, whatever the answer.</summary>
    Task RememberAskedAsync(PlatformActorId actorId, IReadOnlyList<AfterBookingRow> rows, CancellationToken cancellationToken);

    /// <summary>Saves the rows and returns those that could not be saved. Saving what is already saved changes nothing.</summary>
    Task<IReadOnlyList<AfterBookingRow>> SaveAsync(PlatformActorId actorId, IReadOnlyList<AfterBookingRow> rows, CancellationToken cancellationToken);
}
