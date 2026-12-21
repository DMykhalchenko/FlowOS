// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Web.Booking;

internal sealed class InstallPromptSignals(IStudentBookingClient bookings) : IInstallPromptSignals
{
    public Task<bool> HasBookedAsync(PlatformActorId actorId, CancellationToken cancellationToken) =>
        bookings.HasBookedAsync(actorId, cancellationToken);
}
