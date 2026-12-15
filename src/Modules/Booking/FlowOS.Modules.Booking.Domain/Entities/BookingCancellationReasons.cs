// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Booking.Domain.Entities;

public static class BookingCancellationReasons
{
    public const string ClassCancelled = "class_cancelled";

    public const string WalkInAdmissionFailed = "walk_in_admission_failed";

    // DEC-236 item 5 / #7385 — the class the student booked in a hall was moved online and they no longer want it.
    public const string MovedOnline = "moved_online";

    // DEC-255 D21-S5/K10 / #7427 — the leader the student booked with was replaced and they no longer want the class. Same family as MovedOnline: «заняття змінено хостом».
    public const string LeaderReplaced = "leader_replaced";

    // #7486 / DEC-277 item 5 — the host merged two clients of a space and both held an active booking for the same class: the one that does not stay is cancelled by the
    // merge, not by a person. A system code, so no consumer reads it as «a person chose to leave»; the payment of that booking is KEPT (it moves onto the booking that stays),
    // so the refund consumer skips it.
    public const string MergeDuplicate = "merge_duplicate";

    // #8674 / DEC-137 §6 (owner 2026-10-26, O2) — the account merge found the retired person holding a seat of a class the survivor already holds: the duplicate is cancelled by
    // the merge, not by a person. A system code, so nobody is told «someone gave back a seat»; unlike MergeDuplicate its payment is NOT kept — the survivor's own seat stays, so the
    // refund consumer returns the money of this one as for any cancellation.
    public const string AccountMergeDuplicate = "account_merge_duplicate";

    // #12188 / D52-X65 item 2 — the space cancelled ONE person's booking from the class's «Записані» row. Nobody on her side chose to leave, so it is window-free and the
    // payment is returned in full, automatically, as for a cancelled class (D50-S2); a membership seat gets its visit back (no visit is taken); the seat goes to the queue.
    public const string CancelledBySpace = "cancelled_by_space";

    // #8669 — what BookingCancelled carries when the reason is text a person typed: the outbox log is never
    // edited, so the text stays on the booking and in the personal-data projection, and the event says only
    // that someone chose to leave. Consumers already treat an unrecognised code as «a person cancelled».
    public const string Other = "other";

    private static readonly HashSet<string> SystemCodes = new(StringComparer.Ordinal)
    {
        ClassCancelled, WalkInAdmissionFailed, MovedOnline, LeaderReplaced, MergeDuplicate, AccountMergeDuplicate, CancelledBySpace, Other,
        "client_request", "reschedule", "host_transfer", "host_added_in_error",
        "payment_expired", "payment_failed", "payment_never_started",
    };

    public static bool IsSystemCode(string? reason) => reason is not null && SystemCodes.Contains(reason);
}
