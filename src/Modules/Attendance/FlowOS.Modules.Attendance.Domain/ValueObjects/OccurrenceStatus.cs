// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Attendance.Domain.ValueObjects;

/// The life of one gathering.
///
/// <para>Values are EXPLICIT and append-only: this enum is persisted by ordinal, so <c>Closing</c> and
/// <c>Abandoned</c> (#3087) take 2 and 3 rather than slotting <c>Closing</c> between <c>Open</c> and
/// <c>Sealed</c> where it belongs in reading order. Renumbering would silently relabel every occurrence
/// already stored.</para>
///
/// <para><b>Closing</b> — the class is over and the act is not yet settled; the only state in which a
/// closing form is offered. It is not a timer inside the aggregate: <c>IsClosing(now)</c> states the rule
/// and the composition that owns the clock advances the column, because Attendance must not read
/// Scheduling's time (DEC-059).</para>
///
/// <para><b>Abandoned</b> — the class did not happen. Deliberately distinct from sealed-with-nobody-present,
/// which is a positive claim that the room was empty. Until #3087 there was no way to void an occurrence at
/// all, so a class cancelled after its occurrence existed had no exit and would eventually be
/// timeout-sealed as though it had been held and attended by no one.</para>
public enum OccurrenceStatus
{
    Open = 0,
    Sealed = 1,
    Closing = 2,
    Abandoned = 3,
    Moved = 4
}
