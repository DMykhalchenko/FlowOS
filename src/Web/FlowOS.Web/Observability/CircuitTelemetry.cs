// SPDX-License-Identifier: Apache-2.0
using System.Diagnostics.Metrics;

namespace FlowOS.Web.Observability;

// #7239 — the first numbers on how often a person's circuit drops and how long the app stays dead.
// Four rounds (#6474, #6475, #6622, #6932) were each worked from a complaint; none could say how many
// sessions see the reconnect banner or how long they wait. Everything here is operational: a state, a
// duration, two booleans. No user id, tenant id, circuit id, IP or user agent is ever a label.
internal static class CircuitTelemetry
{
    internal const string MeterName = "FlowOS.Circuit";

    private static readonly Meter Meter = new(MeterName);

    internal static readonly Counter<long> ServerEvents =
        Meter.CreateCounter<long>("flowos_circuit_events_total",
            description: "Server-side circuit lifecycle events, by event (opened|closed|connection_up|connection_down).");

    internal static readonly Histogram<double> DisconnectSeconds =
        Meter.CreateHistogram<double>("flowos_circuit_disconnect_seconds", unit: "s",
            description: "Time a circuit's connection stayed down before the client got it back.");

    internal static readonly Histogram<double> LifetimeSeconds =
        Meter.CreateHistogram<double>("flowos_circuit_lifetime_seconds", unit: "s",
            description: "Age of a circuit when it was closed.");

    internal static readonly Counter<long> ClientEpisodes =
        Meter.CreateCounter<long>("flowos_circuit_client_episodes_total",
            description: "Reconnect episodes reported by browsers, by outcome, whether the banner was shown, PWA and hidden-start.");

    internal static readonly Histogram<double> ClientEpisodeSeconds =
        Meter.CreateHistogram<double>("flowos_circuit_client_episode_seconds", unit: "s",
            description: "How long the person waited with the app in view during a reconnect episode, by outcome.");
}
