// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Scheduling;

// DEC-377 / #8294, slice 3 — the columns of D50 W33-07: what of an upcoming class one view may show. Not persisted; the numbers are written out
// only so the table in EventAccess reads the same as the flags.
[Flags]
public enum EventField
{
    None = 0,
    WhenWhereWho = 1,
    Price = 2,
    Availability = 4,        // «Є місця» / «Повно» — a word, never a number
    BookedCount = 8,
    Names = 16,
    FirstTimers = 32,
    PaymentOfEach = 64,
    PaymentSum = 128,
    StudentNote = 256,
    PhoneIfConsented = 512,  // the number itself, only for a student who allowed it (W11-04); «Написати» needs no field
    BookedFrom = 1024,
    Queue = 2048,
    OwnBooking = 4096,
    OwnQueuePlace = 8192,
}
