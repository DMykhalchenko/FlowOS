// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Scheduling.Domain.Entities;

// #3330 — the vocabulary the create form already offered (#3304) but never stored: `Class` and
// `Masterclass` differed only by the create panel's header, and series-ness lived solely in
// ScheduleSlot.RecurrenceGroupId. Persisted as a STRING (SchedulingDbContext), not by ordinal: unlike
// ScheduleSlotStatus this enum has no lifecycle ordering worth an int, and a string sidesteps the
// append-only-enum trap entirely (AGENTS.md, #3087 — inserting a value renumbers everything after it).
public enum ScheduleEventType
{
    Class,
    Series,
    Masterclass,
    // #6765 — a one-to-one session: exactly one seat (INV-SCH-006), never part of a series.
    Individual
}
