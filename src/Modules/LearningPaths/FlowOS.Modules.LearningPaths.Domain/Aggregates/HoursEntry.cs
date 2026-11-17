// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.LearningPaths.Domain.Aggregates;

/// <summary>D20-L1/L2 (DEC-246): minutes an enrolment earned from one attended class. One row per occurrence — the key that makes a redelivered
/// «class sealed» count nothing twice and lets two classes sealed together both land: the total is a sum of rows, never a counter two writers
/// would overwrite.</summary>
public sealed class HoursEntry
{
    public Guid OccurrenceId { get; private set; }
    public int Minutes { get; private set; }
    public DateTimeOffset RecordedAt { get; private set; }

    // Required by EF Core.
    private HoursEntry() { }

    internal HoursEntry(Guid occurrenceId, int minutes, DateTimeOffset recordedAt)
    {
        OccurrenceId = occurrenceId;
        Minutes = minutes;
        RecordedAt = recordedAt;
    }
}
