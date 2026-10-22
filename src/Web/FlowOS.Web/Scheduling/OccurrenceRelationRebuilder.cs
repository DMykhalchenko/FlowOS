// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Scheduling;

// DEC-377 / #8294 — the exact rebuild of the person · occurrence read model, and its check.
//
// Reset the table, replay the outbox log through the handlers that write it, in Sequence order, in batches: the table comes back to what
// the log and the current state of bookings, queue entries and slots say. The handlers re-read that state rather than trusting their
// event's verb, so the replay does not depend on an order the live drain never promised.
//
// The CHECK is the same run inside a transaction that is rolled back: what the table held before is compared with what the replay built, and
// nothing is changed. A drift that a rebuild would fix is reported as rows missing from the table, rows it should not have, and rows whose
// flags or start differ. Both are one transaction on the Scheduling context the handlers share, and neither runs while the live drain is
// writing the same rows (the single web instance runs this at start, before it serves).
//
// A rebuild is committed only when no handler failed: half a rebuilt table would be worse than the drifted one.
public sealed class OccurrenceRelationRebuilder
{
    private const int BatchSize = 500;

    private readonly SchedulingDbContext _scheduling;
    private readonly OutboxDbContext _outbox;
    private readonly IReadOnlyList<IOccurrenceRelationEventHandler> _handlers;
    private readonly ILogger<OccurrenceRelationRebuilder> _logger;

    public OccurrenceRelationRebuilder(
        SchedulingDbContext scheduling, OutboxDbContext outbox, IEnumerable<IOutboxEventHandler> handlers, ILogger<OccurrenceRelationRebuilder> logger)
    {
        _scheduling = scheduling;
        _outbox = outbox;
        _handlers = handlers.OfType<IOccurrenceRelationEventHandler>().ToArray();
        _logger = logger;
    }

    public async Task<OccurrenceRelationRebuildReport> RunAsync(bool commit, CancellationToken cancellationToken)
    {
        var byEventType = _handlers.GroupBy(h => h.EventType).ToDictionary(g => g.Key, g => g.ToArray());
        var eventTypes = byEventType.Keys.ToArray();

        await using var transaction = await _scheduling.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        var before = await SnapshotAsync(cancellationToken).ConfigureAwait(false);

        await _scheduling.PersonOccurrenceRelations.ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        _scheduling.ChangeTracker.Clear();

        var replayed = 0;
        var failed = 0;
        var cursor = 0L;
        while (true)
        {
            var batch = await _outbox.Messages
                .AsNoTracking()
                .Where(m => m.Sequence > cursor && eventTypes.Contains(m.EventType))
                .OrderBy(m => m.Sequence)
                .Take(BatchSize)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            if (batch.Count == 0)
                break;

            foreach (var message in batch)
            {
                foreach (var handler in byEventType[message.EventType])
                {
                    try
                    {
                        await handler.HandleAsync(message, cancellationToken).ConfigureAwait(false);
                        replayed++;
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        failed++;
                        _logger.LogError(ex, "Occurrence relation replay: {Handler} failed on outbox message {Sequence} ({EventType})", handler.GetType().Name, message.Sequence, message.EventType);

                        // The failed handler may have left the shared context with a half-staged change.
                        _scheduling.ChangeTracker.Clear();
                    }
                }

                cursor = message.Sequence;
            }
        }

        var after = await SnapshotAsync(cancellationToken).ConfigureAwait(false);
        var report = Compare(before, after, replayed, failed);

        var committed = commit && failed == 0;
        if (committed)
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        else
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);

        _scheduling.ChangeTracker.Clear();
        return report with { Committed = committed };
    }

    private async Task<Dictionary<(Guid Actor, Guid Slot), (OccurrenceRelationFlags Flags, DateTimeOffset Start)>> SnapshotAsync(CancellationToken cancellationToken)
    {
        var rows = await _scheduling.PersonOccurrenceRelations.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.ToDictionary(r => (r.ActorId.Value, r.SlotId.Value), r => (r.Flags, r.StartUtc));
    }

    private static OccurrenceRelationRebuildReport Compare(
        Dictionary<(Guid Actor, Guid Slot), (OccurrenceRelationFlags Flags, DateTimeOffset Start)> before,
        Dictionary<(Guid Actor, Guid Slot), (OccurrenceRelationFlags Flags, DateTimeOffset Start)> after,
        int replayed,
        int failed)
    {
        var missing = after.Keys.Count(k => !before.ContainsKey(k));
        var extra = before.Keys.Count(k => !after.ContainsKey(k));
        var changed = after.Count(p => before.TryGetValue(p.Key, out var was) && was != p.Value);
        return new OccurrenceRelationRebuildReport(before.Count, after.Count, missing, extra, changed, replayed, failed, Committed: false);
    }
}

// Missing: rows the replay built that the table lacked. Extra: rows the table held that the replay did not build. Changed: the same row with
// other flags or another start. All three zero, with no failures, means the table equals what the log says.
public sealed record OccurrenceRelationRebuildReport(int RowsBefore, int RowsAfter, int Missing, int Extra, int Changed, int Replayed, int Failed, bool Committed)
{
    public bool InSync => Failed == 0 && Missing == 0 && Extra == 0 && Changed == 0;
}
