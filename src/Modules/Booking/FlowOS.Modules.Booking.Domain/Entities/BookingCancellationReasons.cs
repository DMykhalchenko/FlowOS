// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Booking.Domain.Entities;

public static class BookingCancellationReasons
{
    public const string ClassCancelled = "class_cancelled";

    public const string WalkInAdmissionFailed = "walk_in_admission_failed";

    // DEC-236 item 5 / #7385 — the class the student booked in a hall was moved online and they no longer want it.
    public const string MovedOnline = "moved_online";
}
