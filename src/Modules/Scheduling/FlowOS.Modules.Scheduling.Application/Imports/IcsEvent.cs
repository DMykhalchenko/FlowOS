// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Scheduling.Application.Imports;

// Google v2 G1 (#10255) — one VEVENT as read, before any recurrence is expanded. A property the reader could not parse stays null
// and is judged by the handler, so a broken event becomes a visible failed row rather than vanishing from the file.
public sealed record IcsEvent(
    string Uid,
    string Summary,
    string? Description,
    string? Location,
    IcsTime? Start,
    IcsTime? End,
    TimeSpan? Duration,
    string? RecurrenceRule,
    IReadOnlyList<IcsTime> ExcludedDates,
    IcsTime? RecurrenceId,
    bool IsCancelled);
