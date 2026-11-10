// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Practitioner.Application.Hiding;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace FlowOS.Web.Hiding;

/// <summary>
/// #9975, DEC-139 item 8 — says so when a hiding projection is not seeded: while it is not, every public list that reads it shows nobody, because the safe answer to «who is hidden» is «everyone» until it is known.
/// Tagged "deep" only: an unseeded projection empties the catalogue and sitemap, it does not make the rest of the site unready.
/// </summary>
public sealed class HidingProjectionHealthCheck : IHealthCheck
{
    private readonly IHiddenActorProjection _practitioner;

    public HidingProjectionHealthCheck(IHiddenActorProjection practitioner) => _practitioner = practitioner;

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var notReady = new List<string>();
        if (!await _practitioner.IsSeededAsync(cancellationToken).ConfigureAwait(false))
            notReady.Add("practitioner");

        return notReady.Count == 0
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy(
                $"Hiding projection not seeded: {string.Join(", ", notReady)}. Until it is, /practitioners, its search and the sitemap show no one (DEC-139 item 8, fail closed).");
    }
}
