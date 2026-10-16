// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;

namespace FlowOS.Web.Notifications.ActionItems;

// The shape of every handler that turns a domain event into a change of an ActionItem (#7349). They live in Web because
// Web is the composition root: Notifications may not reference Attendance, Payments or Booking, and Web may (AGENTS.md).
//
// Delivery is at-least-once, so each handler is idempotent by what it calls: creating an item that exists, or closing one
// that is closed, changes nothing (CreateActionItemHandler, ResolveActionItemsHandler).
internal abstract class ActionItemOutboxHandler<TEvent> : IOutboxEventHandler
{
    // Declared by each handler as a literal typeof(...): the architecture censuses read the event a handler consumes from
    // its source, and a generic base would hide it from them.
    public abstract string EventType { get; }

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var domainEvent = JsonSerializer.Deserialize<TEvent>(message.Payload)
            ?? throw new InvalidOperationException($"outbox.payload_not_readable:{EventType}");

        await HandleAsync(domainEvent, cancellationToken).ConfigureAwait(false);
    }

    protected abstract Task HandleAsync(TEvent domainEvent, CancellationToken cancellationToken);
}
