// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Web.Booking;

// #7377 — a booking needs the class's format (Booking cannot see Scheduling) and, for a hybrid class, how the person attends. A door
// that offers no choice (staff, the public API, the widget, the Telegram bot, the guest form) books a hybrid class in the hall: that is
// what every such door did before a class could be hybrid, and the person can move online until the start.
internal static class AttendanceModeDefaults
{
    public static AttendanceMode? For(ClassFormat format) => format == ClassFormat.Hybrid ? AttendanceMode.InPerson : null;

    // EventDetailDto.Format carries the enum's name; anything unreadable is the in-person default the column itself has.
    public static ClassFormat Parse(string? format) =>
        Enum.TryParse<ClassFormat>(format, out var parsed) ? parsed : ClassFormat.InPerson;
}
