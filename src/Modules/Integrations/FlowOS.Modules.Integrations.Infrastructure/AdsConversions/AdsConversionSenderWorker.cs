// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Integrations.Application.AdsConversions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Integrations.Infrastructure.AdsConversions;

// DEC-456 (#13976) — tells Meta what the visitors of an ad did. A timer and not an outbox handler: the outbox is drained inside the booking click,
// before the page has recorded the visitor, and a request to Meta does not belong in that click; a throwing handler would also run every other
// subscriber of the same event again. The log gets counts only.
internal sealed class AdsConversionSenderWorker(
    WorkerHeartbeatContext heartbeat,
    IServiceScopeFactory scopeFactory,
    IReleaseFlagGate flags,
    ILogger<AdsConversionSenderWorker> logger)
    : PeriodicWorker(heartbeat, logger)
{
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        if (!flags.IsEnabled(ReleaseFlags.IntegrationsAdsConversions))
            return;

        await using var scope = scopeFactory.CreateAsyncScope();
        var pass = await scope.ServiceProvider.GetRequiredService<SendPendingAdsConversionsHandler>().HandleAsync(cancellationToken).ConfigureAwait(false);

        if (pass.Sent + pass.Refused + pass.Unreachable > 0)
            logger.LogInformation("Ad conversions: {Sent} sent, {Refused} refused, {Unreachable} dataset(s) not reached.", pass.Sent, pass.Refused, pass.Unreachable);
    }
}
