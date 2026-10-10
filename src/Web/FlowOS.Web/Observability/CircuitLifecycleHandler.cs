// SPDX-License-Identifier: Apache-2.0
using System.Diagnostics;
using Microsoft.AspNetCore.Components.Server.Circuits;

namespace FlowOS.Web.Observability;

/// <summary>
/// #7239 — counts the server's side of a circuit's life. Registered Scoped, so one instance serves one
/// circuit and the two timestamps below belong to it alone.
/// </summary>
public sealed class CircuitLifecycleHandler(ILogger<CircuitLifecycleHandler> logger) : CircuitHandler
{
    private readonly long _openedAt = Stopwatch.GetTimestamp();
    private long? _downAt;

    public override Task OnCircuitOpenedAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        Record("opened");
        return Task.CompletedTask;
    }

    public override Task OnConnectionDownAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        _downAt = Stopwatch.GetTimestamp();
        Record("connection_down");
        return Task.CompletedTask;
    }

    public override Task OnConnectionUpAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        Record("connection_up");
        if (_downAt is { } downAt)
        {
            var gap = Stopwatch.GetElapsedTime(downAt);
            _downAt = null;
            CircuitTelemetry.DisconnectSeconds.Record(gap.TotalSeconds);
            logger.LogInformation("Circuit connection restored after {DisconnectedSeconds:F1}s", gap.TotalSeconds);
        }

        return Task.CompletedTask;
    }

    public override Task OnCircuitClosedAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        Record("closed");
        CircuitTelemetry.LifetimeSeconds.Record(Stopwatch.GetElapsedTime(_openedAt).TotalSeconds);
        return Task.CompletedTask;
    }

    private static void Record(string name) =>
        CircuitTelemetry.ServerEvents.Add(1, new KeyValuePair<string, object?>("event", name));
}
