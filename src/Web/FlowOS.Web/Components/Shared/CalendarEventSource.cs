// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

// #6962 — whose event a calendar entry is. Only the student's «Актуальне» merge can produce anything but
// Own: a creator's own classes, a student's own bookings and a booked tracked slot are all Own.
// Values are written out so the numbering is visible; the enum is never persisted.
public enum CalendarEventSource
{
    Own = 0,
    FollowedTeacher = 1,
    FollowedStudio = 2,
    // #13112 — a class of a teacher nearby whom the person does not follow; appended, never inserted.
    Nearby = 3,
}
