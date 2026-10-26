// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Booking.Domain.Entities;

public static class BookingCancellationReasons
{
    public const string ClassCancelled = "class_cancelled";

    public const string WalkInAdmissionFailed = "walk_in_admission_failed";

    // DEC-236 item 5 / #7385 — the class the student booked in a hall was moved online and they no longer want it.
    public const string MovedOnline = "moved_online";

    // #8669 — what BookingCancelled carries when the reason is text a person typed: the outbox log is never
    // edited, so the text stays on the booking and in the personal-data projection, and the event says only
    // that someone chose to leave. Consumers already treat an unrecognised code as «a person cancelled».
    public const string Other = "other";

    private static readonly HashSet<string> SystemCodes = new(StringComparer.Ordinal)
    {
        ClassCancelled, WalkInAdmissionFailed, MovedOnline, Other,
        "client_request", "reschedule", "host_transfer", "host_added_in_error",
        "payment_expired", "payment_failed", "payment_never_started",
    };

    public static bool IsSystemCode(string? reason) => reason is not null && SystemCodes.Contains(reason);
}
