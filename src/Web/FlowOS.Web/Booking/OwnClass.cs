// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Booking;

// #11698 — whose booked list, seats and messages are a person's own: a class they own with no studio, or one held in a rented hall while that class is booked by the actor route — the same rule
// as ActorSlotBooker.IsActorRouteInHall: Release.Booking.RouteByOwner, or a confidential class (#7673) whatever the flag says. Otherwise its students are the studio's clients, and nothing of them
// is the person's to read. The one place the «own class» clients ask.
public static class OwnClass
{
    public static bool IsOf(ScheduleSlot slot, PlatformActorId actor, IReleaseFlagGate flags) =>
        slot.Owner.Kind == SlotOwnerKind.Practitioner
        && slot.Owner.Id == actor.Value
        && (slot.TenantId is null || slot.IsConfidential || flags.IsEnabled(ReleaseFlags.BookingRouteByOwner));
}
