// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Application.Pagination;

// A page is 1-BASED, and this type now REFUSES to be anything else (#2602).
//
// `Skip` is `(Page - 1) * PageSize`, so page 0 is not an off-by-one — it is a NEGATIVE OFFSET, and Postgres
// answers it with `2201X: OFFSET must not be negative`. `Of()` clamped for exactly that reason; the public
// constructor did not, and two callers used the constructor:
//
//   · `MembershipValidationAdapter` — `new PageRequest(0, 10)`, on the path EVERY waitlist promotion takes to
//     check the invited person's membership. So a freed seat THREW instead of being offered, and #2559's
//     "cancelling a booking offers the seat to the next person" could not complete wherever memberships are
//     validated. The queue could not move.
//   · `TelegramBookingAdapter` — `new PageRequest(0, 20)`, the bot's "my bookings" list.
//
// Both were invisible: no test hand-builds a PageRequest with page 0, and the failure exists only against a
// real Postgres. Found by running the waitlist expiry job (#2602) against a live database — the sweep freed
// the seat, then threw on the way to offering it, which is the very defect #2602 was written to fix.
//
// The fix is NOT "correct the two callers". A value object that can be constructed into an invalid state is
// the defect; the next caller would make the same mistake. It clamps here, once, for everyone.
public sealed record PageRequest(int Page, int PageSize)
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    public int Page { get; } = Math.Max(1, Page);
    public int PageSize { get; } = Math.Clamp(PageSize, 1, MaxPageSize);

    public static PageRequest Of(int page, int pageSize) => new(page, pageSize);

    public int Skip => (Page - 1) * PageSize;
}
