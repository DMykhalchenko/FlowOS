// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Booking.Domain.ValueObjects;

// #7635 (DEC-341) — the door a self-made booking came through: the public page of the space (`/s`, the widget, a guest's
// registration on it) or the app. Not BookingSource, which says HOW the booking came to exist (self-service, walk-in,
// invitation) and is stored by ordinal. Stored as a string, nullable: a booking made by staff, a reschedule or a seed
// claims no door, and every row written before the column existed stays null — the host's roster draws nothing for it.
public enum BookedThrough
{
    App = 0,
    PublicPage = 1,
}
