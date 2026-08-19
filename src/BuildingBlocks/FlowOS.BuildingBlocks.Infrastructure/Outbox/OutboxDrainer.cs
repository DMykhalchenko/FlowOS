// SPDX-License-Identifier: Apache-2.0
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FlowOS.BuildingBlocks.Infrastructure.Outbox;

// Reads the event log and gives each event to whoever subscribed to it (ADR-0015).
//
// Separated from the BackgroundService that ticks it, so the drain can be run once, deterministically,
// by a test — a worker you can only observe by waiting for a timer is a worker whose behaviour you
// cannot actually assert.
public sealed class OutboxDrainer
{
    // A handler that keeps throwing must not stall the log forever. After this many attempts the event
    // is left UNHANDLED and skipped — poisoned, and visible as such (Attempts + LastError), never
    // silently marked done. Dropping it quietly would recreate the very defect this whole epic exists
    // to end: an event that the system believes was delivered and was not.
    public const int MaxAttempts = 5;

    private readonly OutboxDbContext _db;
    private readonly IReadOnlyDictionary<string, IOutboxEventHandler[]> _handlers;
    private readonly TimeProvider _clock;
    private readonly ILogger<OutboxDrainer> _logger;

    public OutboxDrainer(
        OutboxDbContext db,
        IEnumerable<IOutboxEventHandler> handlers,
        TimeProvider clock,
        ILogger<OutboxDrainer> logger)
    {
        _db = db;
        _clock = clock;
        _logger = logger;
        _handlers = handlers
            .GroupBy(h => h.EventType, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.Ordinal);
    }

    public async Task<int> DrainAsync(int batchSize, CancellationToken cancellationToken)
    {
        // In commit order. The drain's contract is "what happened, in the order it became true" — so
        // two events about one aggregate can never reach a handler backwards.
        var batch = await _db.Messages
            .Where(m => m.HandledAtUtc == null && m.Attempts < MaxAttempts)
            .OrderBy(m => m.Sequence)
            .Take(batchSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var handled = 0;

        foreach (var message in batch)
        {
            if (!_handlers.TryGetValue(message.EventType, out var subscribers))
            {
                // Nobody subscribes to this event — the normal state for most of the 108 types today,
                // and not an error. Stamp it: HandledAtUtc means "the drain is DONE with this row",
                // not "somebody was told". Leaving it unhandled instead would look more cautious and
                // would in fact wedge the whole pipeline: unsubscribed events would refill every
                // batch, in commit order, forever, and the drain would never reach a row anyone wants.
                //
                // Nothing is lost by stamping it. The row itself stays in the log — a projection is
                // rebuilt by replaying the log in Sequence order (ADR-0015), which does not consult
                // this column at all.
                message.MarkHandled(_clock.GetUtcNow());
                continue;
            }

            try
            {
                foreach (var subscriber in subscribers)
                {
                    await subscriber.HandleAsync(message, cancellationToken).ConfigureAwait(false);
                }

                message.MarkHandled(_clock.GetUtcNow());
                handled++;
            }
            catch (Exception ex)
            {
                message.MarkFailed(ex.Message);
                _logger.LogError(
                    ex,
                    "Outbox handler failed for {EventType} (sequence {Sequence}, attempt {Attempts} of {MaxAttempts}).",
                    message.EventType,
                    message.Sequence,
                    message.Attempts,
                    MaxAttempts);
            }
        }

        await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return handled;
    }
}
