// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Infrastructure.Analytics;

// The projector's OWN position in the outbox log — not an IOutboxEventHandler registration, and not
// the outbox drain's HandledAtUtc. Advancing this cursor and writing the rollup rows it produced happen
// in the SAME SaveChanges, which is what turns the outbox's at-least-once delivery into exactly-once
// PROJECTION (#4149): a crash between the two never happens, because there is no between.
//
// A singleton row (Id is always SingletonId) rather than one row per (tenant, event type): rebuilding
// means resetting this one row to zero and clearing the rollups, not reasoning about many cursors.
public sealed class AnalyticsCursor
{
    public const int SingletonId = 1;

    public int Id { get; private set; } = SingletonId;
    public long LastProcessedSequence { get; private set; }
    public DateTimeOffset? UpdatedAtUtc { get; private set; }

    private AnalyticsCursor() { }

    public static AnalyticsCursor AtZero() => new();

    public void AdvanceTo(long sequence, DateTimeOffset now)
    {
        LastProcessedSequence = sequence;
        UpdatedAtUtc = now;
    }
}
