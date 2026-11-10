// SPDX-License-Identifier: Apache-2.0
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace FlowOS.Web.Hiding;

/// <summary>
/// #9975, DEC-139 item 8 — says so when a hiding projection is not seeded: while it is not, every public read that uses it shows nobody, because the safe answer to «who is hidden» is «everyone» until it is known.
/// Tagged "deep" only: an unseeded projection empties lists, it does not make the rest of the site unready.
/// </summary>
public sealed class HidingProjectionHealthCheck : IHealthCheck
{
    private readonly IReadOnlyList<IHidingConsumer> _consumers;

    public HidingProjectionHealthCheck(IEnumerable<IHidingConsumer> consumers) => _consumers = [.. consumers];

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var notReady = new List<string>();
        foreach (var consumer in _consumers)
        {
            if (!await consumer.IsSeededAsync(cancellationToken).ConfigureAwait(false))
                notReady.Add(consumer.Module);
        }

        return notReady.Count == 0
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy(
                $"Hiding projection not seeded: {string.Join(", ", notReady)}. Until it is, the public reads that use it show no one (DEC-139 item 8, fail closed).");
    }
}
