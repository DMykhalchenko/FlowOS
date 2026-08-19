// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Infrastructure.Outbox;

// A reader of the event log (ADR-0015). Feed projections and notifications are two of these, not two
// mechanisms.
//
// IDEMPOTENCY IS PART OF THE CONTRACT, not a virtue. Delivery is at-least-once by construction: the
// worker can crash after a handler has done its work and before the row is stamped handled, and the
// row will then be handled again. A handler that cannot survive seeing the same event twice WILL
// double-send. There is no configuration that makes this go away, so it is stated here rather than
// left to each handler's good intentions.
public interface IOutboxEventHandler
{
    // The assembly-qualified-free full name of the event type this handler reads, e.g.
    // "FlowOS.Modules.Booking.Domain.Events.BookingCreated".
    string EventType { get; }

    Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken);
}
