// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Booking.Domain.Entities;

// #6379 — the one place `Booking.Create`/`CreateForVenuelessEvent` and `WaitlistEntry.Join` both go
// through to refuse a class's own instructor a place in it, so the rule is implemented once rather than
// copied per aggregate. #6379 itself is what a silently-missing copy costs: `WaitlistEntry.Join` took no
// instructor fact at all and had no guard, while `Booking.Create` refused it three lines away — the same
// parity gap #2523/#4350 already name for this method. `InstructorSelfParticipationGuardTests`
// (tests/Architecture/Booking) fails the build if a future static factory on an aggregate in this
// namespace grants a slot participation with no call into this guard.
//
// Public, not internal: that architecture test resolves this method by reflection from outside this
// assembly, the same way it resolves the public aggregate factories it audits — an `InternalsVisibleTo`
// just to let a test see a stateless guard function is machinery this class does not need.
public static class SlotParticipationGuard
{
    public static void EnsureBookerIsNotSlotInstructor(bool bookerIsSlotInstructor)
    {
        if (bookerIsSlotInstructor)
        {
            throw new InvalidOperationException("booking.instructor_cannot_book_own_class");
        }
    }
}
