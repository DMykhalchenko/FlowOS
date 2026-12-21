// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Web.Booking;

// The one question the install sheet asks of the booking side (#7543, DEC-299): has this person ever booked a class, in any studio? The sheet is offered after the first booking, never at the first sign-in. A narrow seam, so the component does not take the whole student booking client with it.
public interface IInstallPromptSignals
{
    Task<bool> HasBookedAsync(PlatformActorId actorId, CancellationToken cancellationToken);
}
