// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Attendance.Application.Commands;

// #5722 — the single source of truth for DEC-059's "slot end-time + 24h grace", shared by
// OccurrenceTimeoutService (Attendance.Infrastructure) and UnclosedOccurrenceReminderSweeper's
// escalation stage (Web.Attendance) so the two can never drift apart by editing one and not the other.
//
// Both workers are independent hourly PeriodicWorkers started within the same process, with no shared
// clock or ordering guarantee between their ticks — at the exact hour an occurrence first crosses the
// 24h mark, either one's tick can run first. #5722: when the timeout service won that race, it sealed
// the occurrence before the escalation sweep ever saw it as still Open, so the host was never told the
// class was abandoned. EscalationHandoffBuffer gives the escalation sweep one full sweep interval of
// head start: the timeout service only acts on an occurrence once it is overdue by GraceWindow PLUS
// this buffer, which guarantees at least one escalation tick has already run (both workers tick hourly,
// so a window this wide cannot elapse without one) regardless of which worker's tick happens to fire
// first in any given hour. DEC-059 itself is unchanged — the nominal grace stays 24h, this only bounds
// how much later than that the system-initiated seal is allowed to land.
//
// #5807 — the "both workers tick hourly" half of that guarantee depends on UnclosedOccurrenceReminderService
// actually getting a tick in on every host start (RunOnStart => true there), precisely because
// OccurrenceTimeoutService's own RunOnStart => false means its first check after any restart still
// waits this buffer out before acting.
public static class OccurrenceTimeoutPolicy
{
    public static readonly TimeSpan GraceWindow = TimeSpan.FromHours(24);
    public static readonly TimeSpan EscalationHandoffBuffer = TimeSpan.FromHours(1);

    // What OccurrenceTimeoutService actually cuts off on — GraceWindow alone would race the escalation
    // sweep, which anchors on GraceWindow directly (see UnclosedOccurrenceReminderSweeper.EscalationDelay).
    public static readonly TimeSpan TimeoutCutoffWindow = GraceWindow + EscalationHandoffBuffer;
}
