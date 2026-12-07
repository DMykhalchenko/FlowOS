// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Billing;

// #12093 — the clock around ProCardMissingReminderSweeper, resolved from a fresh child scope every tick.
internal sealed class ProCardMissingReminderService : PeriodicWorker
{
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromHours(1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ProCardMissingReminderService> _logger;

    public ProCardMissingReminderService(
        WorkerHeartbeatContext heartbeat, IServiceScopeFactory scopeFactory, ILogger<ProCardMissingReminderService> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sweeper = scope.ServiceProvider.GetRequiredService<ProCardMissingReminderSweeper>();
        var requested = await sweeper.SweepAsync(cancellationToken).ConfigureAwait(false);
        if (requested > 0)
            _logger.LogInformation("ProCardMissingReminder: requested {Count} notification(s) this sweep.", requested);
    }
}
