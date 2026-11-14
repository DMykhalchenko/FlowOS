// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Integrations.Infrastructure.PowerSchedule;

/// <summary>Runs <see cref="PowerSchedulePoller"/> on the configured interval (<see cref="OutageDataUaOptions.PollInterval"/>), with the worker heartbeat.</summary>
public sealed class PowerScheduleSyncWorker(
    WorkerHeartbeatContext heartbeat,
    PowerSchedulePoller poller,
    ILogger<PowerScheduleSyncWorker> logger) : PeriodicWorker(heartbeat, logger)
{
    protected override Task ExecuteTickAsync(CancellationToken cancellationToken) => poller.PollAsync(cancellationToken);
}
