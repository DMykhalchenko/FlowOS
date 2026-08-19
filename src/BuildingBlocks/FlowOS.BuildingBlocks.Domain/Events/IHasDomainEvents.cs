// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Domain.Events;

// The contract that lets persistence SEE an aggregate's domain events (ADR-0015, #2549).
//
// Until now there was none: 38 aggregates each exposed `IReadOnlyCollection<object> DomainEvents`
// by coincidence of shape, related by no type — so a SaveChanges override had nothing to bind to.
// It could not ask an entity "do you carry events?", because nothing said so. That is why every
// module's EF mapping could declare `b.Ignore(x => x.DomainEvents)` and the events simply vanished:
// most of the ~106 event types raised, appended, and read by no one (#2544). That vanishing is over —
// the outbox interceptor drains this collection off the aggregate instance in its own transaction, and
// `Ignore(DomainEvents)` is now just mapping hygiene (#3187). The remaining gap is a CONSUMER per event
// type, not delivery.
//
// The aggregates keep their own private lists exactly as they are. This only names the shape they
// already have, so the outbox can drain it inside the aggregate's own transaction.
public interface IHasDomainEvents
{
    IReadOnlyCollection<object> DomainEvents { get; }

    // Called by persistence AFTER the events have been written to the outbox, never by the domain.
    void ClearDomainEvents();
}
