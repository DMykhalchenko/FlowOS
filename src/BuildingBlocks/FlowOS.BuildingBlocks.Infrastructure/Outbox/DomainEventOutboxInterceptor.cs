// SPDX-License-Identifier: Apache-2.0
using System.Data.Common;
using System.Runtime.CompilerServices;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;

using FlowOS.BuildingBlocks.Domain.Privacy;

using FlowOS.BuildingBlocks.Infrastructure.Privacy;

namespace FlowOS.BuildingBlocks.Infrastructure.Outbox;

// Drains every tracked aggregate's domain events into the outbox — INSIDE the same SaveChanges, and
// therefore inside the same transaction (ADR-0015, #2549).
//
// An interceptor rather than 16 SaveChangesAsync overrides: an override is 16 places to add the
// drain and 16 places for the next DbContext to forget it. The interceptor is registered once, at
// composition, and a context cannot silently opt out of it.
//
// This is what makes the atomicity claim true rather than approximate: the outbox rows are added to
// the SAME ChangeTracker as the aggregate, so they are written by the SAME INSERT batch in the SAME
// transaction. If the aggregate's commit fails, no event exists. An in-process dispatcher after
// SaveChanges cannot say that — it fires on work that may still roll back, or fails to fire on work
// that committed.
public sealed class DomainEventOutboxInterceptor : ISaveChangesInterceptor, IDbTransactionInterceptor
{
    private readonly TimeProvider _clock;
    private readonly ILogger<DomainEventOutboxInterceptor>? _logger;

    // #10905 — what each save is about to commit, kept until the save is known to have committed: a trail that logs before the commit
    // records events of a transaction that may roll back, which is worse than no trail. Keyed by the context, so concurrent contexts never mix.
    private readonly ConditionalWeakTable<DbContext, List<CommittedEvent>> _pending = new();

    private sealed record CommittedEvent(string EventType, string AggregateType, string AggregateId, Guid? TenantId, DateTimeOffset OccurredAt);

    // The logger is optional so a context built by hand (the integration tests) keeps working without one.
    public DomainEventOutboxInterceptor(TimeProvider clock, ILogger<DomainEventOutboxInterceptor>? logger = null)
    {
        _clock = clock;
        _logger = logger;
    }

    // SavedChanges fires when the SAVE finished, which is the commit only when the save owned its transaction. Under an outer explicit transaction
    // (the slot-capacity lock in BookingRepository, the PaymentsDbContext lock) the save is done but nothing has committed yet and the unit of work
    // may still roll back — so a context with a current transaction keeps its trail until TransactionCommitted, and drops it on rollback.
    public int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        if (eventData.Context?.Database.CurrentTransaction is null)
            LogCommitted(eventData.Context);

        return result;
    }

    public ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        if (eventData.Context?.Database.CurrentTransaction is null)
            LogCommitted(eventData.Context);

        return ValueTask.FromResult(result);
    }

    public void TransactionCommitted(DbTransaction transaction, TransactionEndEventData eventData) => LogCommitted(eventData.Context);

    public Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        LogCommitted(eventData.Context);
        return Task.CompletedTask;
    }

    public void TransactionRolledBack(DbTransaction transaction, TransactionEndEventData eventData) => Forget(eventData.Context);

    public Task TransactionRolledBackAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        Forget(eventData.Context);
        return Task.CompletedTask;
    }

    public void TransactionFailed(DbTransaction transaction, TransactionErrorEventData eventData) => Forget(eventData.Context);

    public Task TransactionFailedAsync(DbTransaction transaction, TransactionErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        Forget(eventData.Context);
        return Task.CompletedTask;
    }

    public void SaveChangesFailed(DbContextErrorEventData eventData) => Forget(eventData.Context);

    public Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        Forget(eventData.Context);
        return Task.CompletedTask;
    }

    public void SaveChangesCanceled(DbContextEventData eventData, CancellationToken cancellationToken = default) => Forget(eventData.Context);

    public Task SaveChangesCanceledAsync(DbContextEventData eventData, CancellationToken cancellationToken = default)
    {
        Forget(eventData.Context);
        return Task.CompletedTask;
    }

    private void Forget(DbContext? context)
    {
        if (context is not null)
            _pending.Remove(context);
    }

    // One line per committed event: WHAT happened, to WHICH aggregate, in WHICH tenant. Every module gets the same trail, so a failure that
    // crosses modules (a payment, then its order, then a booking) reads as one sequence ordered by time. The payload is deliberately not logged
    // (personal data, amounts of other people's money); the aggregate id is the key to read it in the database.
    private void LogCommitted(DbContext? context)
    {
        if (context is null || !_pending.TryGetValue(context, out var committed))
            return;

        _pending.Remove(context);
        if (_logger is null)
            return;

        foreach (var e in committed)
        {
            _logger.LogInformation(
                "Domain event {EventType} committed on {AggregateType} {AggregateId} (tenant {TenantId}, occurred {OccurredAt}).",
                e.EventType, e.AggregateType, e.AggregateId, e.TenantId, e.OccurredAt);
        }
    }

    public ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Drain(eventData.Context);
        return ValueTask.FromResult(result);
    }

    public InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Drain(eventData.Context);
        return result;
    }

    private void Drain(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        var carriers = context.ChangeTracker
            .Entries<IHasDomainEvents>()
            .Where(e => e.Entity.DomainEvents.Count > 0)
            .ToList();

        if (carriers.Count == 0)
        {
            return;
        }

        var now = _clock.GetUtcNow();
        var trail = _pending.GetOrCreateValue(context);

        foreach (var entry in carriers)
        {
            // The scope comes from the AGGREGATE, never from the event: a tenant-owned aggregate's
            // events belong to its tenant, a platform-owned one's belong to the platform. 32 of the
            // 106 event types carry no TenantId of their own, so reading it off the event would
            // either fabricate one or drop the event.
            //
            // INullableTenantOwned (DEC-109) is checked before ITenantOwned's own — never after —
            // for an aggregate that is SOMETIMES tenant-owned (ScheduleSlot: a studio's own hall vs.
            // a venue-less event): reading its real, possibly-null TenantId is correct in both cases,
            // where falling through to `_ => null` would wrongly null out the 99% case that DOES have
            // a tenant, because that aggregate no longer implements ITenantOwned at all.
            TenantId? tenant = entry.Entity switch
            {
                INullableTenantOwned owned => owned.TenantId,
                ITenantOwned owned => owned.TenantId,
                _ => null,
            };

            foreach (var domainEvent in entry.Entity.DomainEvents)
            {
                var occurredAt = OccurredAt(domainEvent, now);

                context.Add(OutboxMessage.For(
                    tenant,
                    domainEvent.GetType().FullName ?? domainEvent.GetType().Name,
                    JsonSerializer.Serialize(domainEvent, domainEvent.GetType()),
                    occurredAt));

                Project(context, domainEvent, occurredAt);

                if (_logger is not null)
                {
                    trail.Add(new CommittedEvent(
                        domainEvent.GetType().Name, entry.Entity.GetType().Name, AggregateId(entry), tenant?.Value, occurredAt));
                }
            }

            entry.Entity.ClearDomainEvents();
        }
    }

    // The personal-data projection (#4618, ruling on #4539). An event that carries personal data
    // describes ITSELF into a sink; nothing here knows a single concrete event type, and no module's
    // event shape is known outside that module.
    //
    // It happens HERE, and not on the drain, for a reason that only became visible when the drain was
    // tried: OutboxDrainer dispatches by exact EventType STRING, so a generic reader would first have
    // to turn that string back into a Type — reflection, a type map, and a new silent failure whenever
    // resolution missed. At this point the event is still a live object, so `is ICarriesPersonalData`
    // is a plain type test. The projection is also written in the aggregate's own transaction, which
    // means it can never lag the data it describes: an export is never quietly out of date.
    //
    // Nothing here resolves the client onto an account. That needs a query, and a query inside
    // SaveChanges runs on a context that is mid-save; the row is written unresolved and a background
    // pass attaches it. See PersonalDataRecord.ActorId.
    private static void Project(DbContext context, object domainEvent, DateTimeOffset occurredAt)
    {
        // The symmetric half. An aggregate that scrubs its own fields does not reach the projection's
        // copy of them, so erasure has to be told. The instruction is written here, in the erasing
        // transaction, and carried out by a sweep — deleting the records means querying for them, and a
        // query inside SaveChanges runs on a context that is mid-save. Late, but never lost.
        if (domainEvent is IErasesPersonalData eraser && !eraser.ErasedSubject.IsUnknown)
        {
            context.Add(PersonalDataErasure.Requested(eraser.ErasedSubject, occurredAt));
        }

        if (domainEvent is not ICarriesPersonalData carrier)
        {
            return;
        }

        var described = new DescribedPersonalData();
        carrier.Describe(described);

        foreach (var entry in described.Entries)
        {
            // Data about nobody has no file to go in, and filing it under a guess would put it in
            // somebody else's. A describing event that produced no fields is likewise nothing to keep.
            if (entry.Subject.IsUnknown || !entry.HasFields)
            {
                continue;
            }

            context.Add(PersonalDataRecord.Described(
                entry.Subject,
                entry.Section,
                entry.ToJson(),
                occurredAt));
        }
    }

    private static string AggregateId(Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry entry)
    {
        var key = entry.Metadata.FindPrimaryKey();
        if (key is null)
            return "?";

        return string.Join(
            ",",
            key.Properties.Select(p =>
            {
                var value = entry.Property(p.Name).CurrentValue;
                return value?.GetType().GetProperty("Value")?.GetValue(value)?.ToString() ?? value?.ToString() ?? "?";
            }));
    }

    // The domain often stamps the moment on the event itself (ClientCreated carries UtcNow). Use it
    // when it is there — the event knows when it happened better than the transaction that persisted
    // it does.
    //
    // Matched by EXACT name, never by "a DateTimeOffset with 'At' in it". That looser rule would
    // happily read a booking event's StartAtUtc — the moment the CLASS starts — and record it as the
    // moment the event happened. A feed ordered by that would place tomorrow's booking in tomorrow's
    // history. When in doubt, the commit time is honest; a guessed timestamp is not.
    private static readonly string[] OccurredAtNames = ["OccurredAtUtc", "OccurredAt"];

    private static DateTimeOffset OccurredAt(object domainEvent, DateTimeOffset fallback)
    {
        foreach (var name in OccurredAtNames)
        {
            if (domainEvent.GetType().GetProperty(name)?.GetValue(domainEvent) is DateTimeOffset value)
            {
                return value;
            }
        }

        return fallback;
    }
}
