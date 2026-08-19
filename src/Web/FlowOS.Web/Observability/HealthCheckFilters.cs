// SPDX-License-Identifier: Apache-2.0
using Microsoft.Extensions.Diagnostics.HealthChecks;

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
}
