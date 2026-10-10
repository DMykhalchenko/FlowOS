// SPDX-License-Identifier: Apache-2.0
using System.Diagnostics;
namespace FlowOS.Web.Observability;

// #7239 — receives the browser's report of one reconnect episode (circuit-telemetry.js, sendBeacon).
// Anonymous on purpose: the people who most need counting are the ones whose circuit is dead or whose
// session just lapsed. What it accepts is bounded so it cannot be used to mint metric series: the outcome
// is matched against a closed list, the booleans are booleans, and the duration is clamped.
internal static class CircuitTelemetryEndpoints
{
    private static readonly HashSet<string> Outcomes = ["recovered", "rejected", "resume-failed", "unanswered"];
    private const int MaxDurationMs = 10 * 60 * 1000;

    internal static IEndpointRouteBuilder MapCircuitTelemetryEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/telemetry/circuit", (CircuitClientReport? report) =>
            Accept(report) ? Results.NoContent() : Results.BadRequest())
            .RequireRateLimiting("anonymous");

        return app;
    }

    internal static bool Accept(CircuitClientReport? report)
    {
        if (report?.Outcome is not { } outcome || !Outcomes.Contains(outcome))
            return false;

        var tags = new TagList
        {
            { "outcome", outcome },
            { "banner", report.BannerShown },
            { "standalone", report.Standalone },
            { "hidden_start", report.StartedHidden },
        };
        CircuitTelemetry.ClientEpisodes.Add(1, tags);
        CircuitTelemetry.ClientEpisodeSeconds.Record(
            Math.Clamp(report.DurationMs, 0, MaxDurationMs) / 1000.0,
            new KeyValuePair<string, object?>("outcome", outcome));
        return true;
    }
}
