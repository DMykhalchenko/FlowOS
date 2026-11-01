// SPDX-License-Identifier: Apache-2.0
using System.Diagnostics.Metrics;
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

    public const string MeterName = "FlowOS.Outbox";
    public const string PoisonedCounterName = "flowos.outbox.poisoned";

    // A static meter: the drainer is constructed per drain with no IMeterFactory to hand, and the
    // counter must be one series across constructions.
    private static readonly Meter Meter = new(MeterName);

    private static readonly Counter<long> Poisoned = Meter.CreateCounter<long>(
        PoisonedCounterName,
        description: "Outbox messages that reached MaxAttempts and will no longer be delivered.");

    // True when the LAST drain recorded a handler failure (a message's Attempts went up). The worker reads it to keep the
    // old retry cadence: the drain has no time-based backoff of its own — a failed message is retried on every drain and
    // gets MaxAttempts of them — so a worker that drains again the moment a NOTIFY arrives would spend all of them in
    // milliseconds on a failure that a second would have cured (#7839).
    public bool HadFailures { get; private set; }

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

    // afterSequence lets a caller that has just committed events of its own (the demo seed, which runs
    // before the background worker exists) deliver ONLY those, leaving every older row to the worker. The
    // default, 0, is every row — the worker's behaviour, unchanged. Rows below the watermark are not
    // skipped for good, only for this call; no handler sees an event of an aggregate before an earlier
    // event of the same aggregate, because an aggregate's events are all newer than a watermark taken
    // before the aggregate existed.
    public async Task<int> DrainAsync(int batchSize, CancellationToken cancellationToken, long afterSequence = 0)
    {
        // #7756 — on PostgreSQL the batch is CLAIMED: it is read FOR UPDATE SKIP LOCKED inside a transaction that lasts
        // until the rows are stamped. Two drains that overlap (the background worker and an inline drain after a
        // booking, say) then take DIFFERENT rows instead of the same ones, so in the ordinary case no message is
        // delivered twice. This is the first of two mechanisms, not the only one: delivery stays at least once (a
        // crash after a handler ran and before the stamp commits redelivers), which is why every subscriber is also
        // idempotent. Providers that cannot lock rows (SQLite in the fast gate) keep the plain read; nothing there
        // drains concurrently.
        //
        // What the claim costs, stated: «in commit order» now holds WITHIN a batch, not across two concurrent
        // drains — drain B may hold later rows while drain A still handles earlier ones. Two events about one
        // aggregate are written by one transaction at a time, so they land in one batch in the ordinary case; a
        // handler that needs the strict global order must not rely on it.
        HadFailures = false;

        await using var claim = _db.Database.IsNpgsql() && _db.Database.CurrentTransaction is null
            ? await _db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false)
            : null;

        // In commit order. The drain's contract is "what happened, in the order it became true" — so
        // two events about one aggregate can never reach a handler backwards.
        var batch = claim is not null
            ? await _db.Messages
                .FromSql($"""
                    SELECT * FROM flowos.outbox_messages
                    WHERE sequence > {afterSequence} AND handled_at_utc IS NULL AND attempts < {MaxAttempts}
                    ORDER BY sequence
                    LIMIT {batchSize}
                    FOR UPDATE SKIP LOCKED
                    """)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false)
            : await _db.Messages
                .Where(m => m.Sequence > afterSequence && m.HandledAtUtc == null && m.Attempts < MaxAttempts)
                .OrderBy(m => m.Sequence)
                .Take(batchSize)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

        var handled = 0;

        try
        {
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

                // Each subscriber gets its OWN try/catch (#5262): a throwing handler must not deny the event
                // to a co-subscriber registered after it. Failures are collected rather than isolated per
                // handler in the ROW, though — Attempts/LastError still live on the message, not on a
                // (message, handler) pair, so a retry re-invokes every subscriber for this message, including
                // ones that already succeeded, and after MaxAttempts the row is skipped for all of them, not
                // just the one that kept failing. That is deliberate, not an oversight: every handler is
                // already contracted to be idempotent under at-least-once delivery (IOutboxEventHandler,
                // ADR-0015), so re-invoking a successful handler is exactly the case that contract already
                // covers. See docs/architecture/domain-event-outbox.md → "Per-handler isolation, and what a
                // retry still does" for the full reasoning and the schema cost of the per-handler alternative.
                List<(IOutboxEventHandler Handler, Exception Error)>? failures = null;

                foreach (var subscriber in subscribers)
                {
                    try
                    {
                        await subscriber.HandleAsync(message, cancellationToken).ConfigureAwait(false);
                    }
                    catch (Exception ex)
                    {
                        // A cancellation is the drain shutting down, not a handler defect — propagate it
                        // instead of running the remaining subscribers against an already-cancelled token.
                        if (cancellationToken.IsCancellationRequested)
                        {
                            throw;
                        }

                        (failures ??= []).Add((subscriber, ex));
                    }
                }

                if (failures is null)
                {
                    message.MarkHandled(_clock.GetUtcNow());
                    handled++;
                    continue;
                }

                foreach (var (handler, error) in failures)
                {
                    _logger.LogError(
                        error,
                        "Outbox handler {HandlerType} failed for {EventType} (sequence {Sequence}, attempt " +
                        "{Attempts} of {MaxAttempts}). Other subscribers of this message still ran.",
                        handler.GetType().FullName,
                        message.EventType,
                        message.Sequence,
                        message.Attempts,
                        MaxAttempts);
                }

                var lastError = failures.Count == 1
                    ? failures[0].Error.Message
                    : string.Join("; ", failures.Select(f => $"{f.Handler.GetType().Name}: {f.Error.Message}"));

                message.MarkFailed(lastError);
                HadFailures = true;

                // Only the attempt that CROSSES the ceiling alerts: a row at MaxAttempts is never selected
                // again, so this fires once per message, not once per drain tick.
                if (message.Attempts == MaxAttempts)
                {
                    ReportPoisoned(message, failures.Select(f => f.Handler.GetType().Name), lastError);
                }
            }
        }
        catch (Exception) when (cancellationToken.IsCancellationRequested)
        {
            // #9211 — the host is stopping (a redeploy) part-way through a batch. Every message handled so far has already
            // had its effects committed elsewhere (a notification row, which the dispatch workers send within seconds);
            // abandoning the claim would roll their stamps back and the next instance would hand all of them to their
            // handlers again, whose pending-only duplicate check no longer sees a row that has been Sent — the user gets
            // everything a second time. So the stamps made so far are kept, and only the message in flight is left for
            // the next drain. Not cancellable on purpose: it is the one write that must happen after cancellation.
            await _db.SaveChangesAsync(CancellationToken.None).ConfigureAwait(false);
            if (claim is not null)
                await claim.CommitAsync(CancellationToken.None).ConfigureAwait(false);
            throw;
        }

        await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        if (claim is not null)
            await claim.CommitAsync(cancellationToken).ConfigureAwait(false);
        return handled;
    }

    // The event is lost for its consumers from here on; the row stays as the record. The counter is
    // tagged by event type only — a tenant tag would be unbounded cardinality — and the log line carries
    // the tenant and the error for whoever the alert routes to.
    private void ReportPoisoned(OutboxMessage message, IEnumerable<string> consumers, string lastError)
    {
        Poisoned.Add(1, new KeyValuePair<string, object?>("event_type", message.EventType));

        _logger.LogCritical(
            "Outbox message poisoned: {EventType} (sequence {Sequence}) reached {MaxAttempts} attempts and " +
            "will no longer be delivered. Consumers {Consumers}, tenant {TenantId}, last error: {LastError}",
            message.EventType,
            message.Sequence,
            MaxAttempts,
            string.Join(", ", consumers),
            message.TenantId?.ToString() ?? "platform",
            lastError);
    }
}
