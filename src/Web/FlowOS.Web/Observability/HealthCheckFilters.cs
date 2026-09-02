// SPDX-License-Identifier: Apache-2.0
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using System.Text.Json;

namespace FlowOS.Web.Observability;

/// <summary>
/// The predicates behind <c>/health/live</c>, <c>/health/ready</c> and <c>/health/deep</c>, named so a test
/// can assert on the SAME delegate the endpoint uses.
/// <para>
/// #3948 — <c>MapHealthChecks("/health/live")</c> was registered with no predicate, and a null predicate
/// means RUN EVERY REGISTRATION. So `live` was never "process liveness only" as
/// <c>docs/operations/health-checks.md</c> describes it: it ran all seventeen DbContext checks, and adding
/// the worker checks would have put a stale sweeper on the endpoint whose documented response is to restart
/// the container — the one response that erases the evidence, since a freshly started worker sweeps at once.
/// The guard test asserting "worker checks are not tagged live" could not have caught this either: it
/// checked the registrations' tags, and the endpoint filtered on nothing.
/// </para>
/// </summary>
internal static class HealthCheckFilters
{
    /// <summary>The process answered. Nothing about a dependency belongs here — see the note above.</summary>
    internal static readonly Func<HealthCheckRegistration, bool> Live = _ => false;

    internal static readonly Func<HealthCheckRegistration, bool> Ready = check => check.Tags.Contains("ready");

    internal static readonly Func<HealthCheckRegistration, bool> Deep = check => check.Tags.Contains("deep");

    /// <summary>
    /// <c>/health/migrations</c> — the narrow question "does this image have migrations the database has
    /// not applied", asked on its own so a deploy step gets an unambiguous answer. Filtered rather than
    /// folded into <c>deep</c>: a deep response that is Unhealthy for any of twenty reasons cannot tell a
    /// machine which reason it was, and the deploy step needs exactly this one (FlowOS#4975).
    /// </summary>
    internal static readonly Func<HealthCheckRegistration, bool> Migrations = check => check.Tags.Contains("migrations");

    /// <summary>
    /// The default writer emits only the word "Unhealthy", which sends the operator back to the host to
    /// find out WHICH migration is missing — the hunt that made 2026-09-02 take thirty minutes. This one
    /// emits the check's description and data, so the deploy step can name the pending migrations in its
    /// own failure output. Shape follows <c>docs/operations/health-checks.md</c> → Suggested Response Shape.
    /// </summary>
    internal static Task WriteMigrationsResponseAsync(HttpContext http, HealthReport report)
    {
        http.Response.ContentType = "application/json; charset=utf-8";

        var payload = new
        {
            status = report.Status.ToString(),
            timestampUtc = DateTimeOffset.UtcNow,
            checks = report.Entries.Select(e => new
            {
                name = e.Key,
                status = e.Value.Status.ToString(),
                durationMs = (long)e.Value.Duration.TotalMilliseconds,
                description = e.Value.Description,
                data = e.Value.Data,
            }),
        };

        // No exception detail: this endpoint is internal-only, but "internal-only" is a deployment
        // property and not a reason to put a stack trace in a response body (health-checks.md →
        // Exposure and Security). The check itself already reduces an exception to its type name.
        return http.Response.WriteAsync(JsonSerializer.Serialize(payload));
    }
}
