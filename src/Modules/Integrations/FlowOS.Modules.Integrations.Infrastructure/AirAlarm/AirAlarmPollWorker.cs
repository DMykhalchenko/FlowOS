// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Integrations.Infrastructure.AirAlarm;

/// <summary>Runs <see cref="AirAlarmPoller"/> on <see cref="AirAlarmOptions.PollInterval"/>, with the worker heartbeat.</summary>
public sealed class AirAlarmPollWorker(
    WorkerHeartbeatContext heartbeat,
    AirAlarmPoller poller,
    ILogger<AirAlarmPollWorker> logger) : PeriodicWorker(heartbeat, logger)
{
    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken) =>
        await poller.PollAsync(cancellationToken).ConfigureAwait(false);
}
