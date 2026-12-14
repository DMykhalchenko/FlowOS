// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.DeveloperPlatform.Application.Webhooks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.DeveloperPlatform.Infrastructure.Webhooks;

public sealed class WebhookDeliveryWorker(
    IServiceScopeFactory scopes, WorkerHeartbeatContext heartbeat, ILogger<WebhookDeliveryWorker> logger)
    : PeriodicWorker(heartbeat, logger)
{
    public static readonly TimeSpan TickInterval = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<DispatchDueWebhooksHandler>().HandleAsync(cancellationToken).ConfigureAwait(false);
    }
}
