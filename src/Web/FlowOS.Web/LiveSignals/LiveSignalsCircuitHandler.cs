// SPDX-License-Identifier: Apache-2.0
using Microsoft.AspNetCore.Components.Server.Circuits;

namespace FlowOS.Web.LiveSignals;

// Two circuit events matter to live signals (#7452, D22-L4).
//
//  · A RECONNECT: signals published while the connection was down are lost and not replayed, so every live screen
//    re-reads everything. OnConnectionUpAsync fires for the first connection too — that is skipped, a component has
//    just loaded its data and re-reading it would only do the work twice.
//  · The circuit CLOSING: its subscriptions must go with it, or the broker keeps calling components that no
//    longer exist.
//
// Registered per circuit: Blazor resolves circuit handlers from the circuit's own DI scope, so the CircuitLiveSignals
// injected here is the very instance the components of that circuit use.
internal sealed class LiveSignalsCircuitHandler(CircuitLiveSignals live) : CircuitHandler
{
    private bool _connectedBefore;

    public override Task OnConnectionUpAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        if (!_connectedBefore)
        {
            _connectedBefore = true;
            return Task.CompletedTask;
        }

        return live.NotifyReconnectedAsync();
    }

    public override Task OnCircuitClosedAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        live.Dispose();
        return Task.CompletedTask;
    }
}
