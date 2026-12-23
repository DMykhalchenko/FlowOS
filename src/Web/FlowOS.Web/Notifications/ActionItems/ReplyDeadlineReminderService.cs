// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;

namespace FlowOS.Web.Notifications.ActionItems;

// #10483 — the clock around ReplyDeadlineReminderSweeper, resolved from a fresh child scope every tick. Five minutes: the lead is two hours, so a reminder is at
// most five minutes late, and a missed tick is covered by the next one seeing the same lead.
internal sealed class ReplyDeadlineReminderService : PeriodicWorker
{
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(5);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ReplyDeadlineReminderService> _logger;

    public ReplyDeadlineReminderService(
        WorkerHeartbeatContext heartbeat, IServiceScopeFactory scopeFactory, ILogger<ReplyDeadlineReminderService> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sweeper = scope.ServiceProvider.GetRequiredService<ReplyDeadlineReminderSweeper>();
        var requested = await sweeper.SweepAsync(cancellationToken).ConfigureAwait(false);
        if (requested > 0)
            _logger.LogInformation("ReplyDeadlineReminder: requested {Count} notification(s) this sweep.", requested);
    }
}
