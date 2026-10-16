// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Application.LiveSignals;

// The broker of live signals (ADR-0026, DEC-263): a data-free «something changed» from an outbox consumer to the
// screens of the people it concerns. A contract here and an implementation in Web — NO module publishes a signal;
// a module raises a domain event, and a Web-composed outbox handler turns it into a signal.
//
// Delivery is best-effort by design: a signal published while nobody subscribes is dropped, and after a circuit
// reconnect (or a process restart) a component re-reads everything instead of waiting for signals it missed
// (D22-L4). So a subscriber must be correct WITHOUT any signal — the signal only makes it faster.
public interface ILiveSignals
{
    // Never throws for a subscriber's failure: one broken screen must not stop the others, and a publisher is an
    // outbox handler whose exception would poison the message for every OTHER subscriber of the same event.
    ValueTask PublishAsync(LiveSignalScope scope, LiveSignal signal, CancellationToken cancellationToken);

    // The subscription lives until the returned handle is disposed. Disposing twice is harmless.
    IDisposable Subscribe(LiveSignalScope scope, Func<LiveSignal, Task> onSignal);
}
