// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Scheduling.Domain.ValueObjects;

// How a slot series advances between occurrences (issue #2171). Weekly = +7 days, Monthly = +1 month,
// preserving the first occurrence's time-of-day and duration. No RRULE machinery — each occurrence is
// an ordinary ScheduleSlot linked by a shared RecurrenceGroupId.
public enum RecurrenceFrequency
{
    Weekly = 0,
    Monthly = 1,
}
