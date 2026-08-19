// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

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
public sealed class DomainEventOutboxInterceptor : ISaveChangesInterceptor
{
    private readonly TimeProvider _clock;

    public DomainEventOutboxInterceptor(TimeProvider clock) => _clock = clock;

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

        foreach (var entry in carriers)
        {
            // The scope comes from the AGGREGATE, never from the event: a tenant-owned aggregate's
            // events belong to its tenant, a platform-owned one's belong to the platform. 32 of the
            // 106 event types carry no TenantId of their own, so reading it off the event would
            // either fabricate one or drop the event.
            TenantId? tenant = entry.Entity switch
            {
                ITenantOwned owned => owned.TenantId,
                _ => null,
            };

            foreach (var domainEvent in entry.Entity.DomainEvents)
            {
                context.Add(OutboxMessage.For(
                    tenant,
                    domainEvent.GetType().FullName ?? domainEvent.GetType().Name,
                    JsonSerializer.Serialize(domainEvent, domainEvent.GetType()),
                    OccurredAt(domainEvent, now)));
            }

            entry.Entity.ClearDomainEvents();
        }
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
