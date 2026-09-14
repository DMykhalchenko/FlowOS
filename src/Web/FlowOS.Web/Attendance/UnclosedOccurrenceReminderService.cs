// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Attendance;

// #5624 — the clock around UnclosedOccurrenceReminderSweeper. Same shape as ClassLifecycleService /
// OccurrenceTimeoutService: a thin hourly timer around a scoped sweeper, resolved from a fresh child
// scope every tick (this is a hosted service with no circuit). The decision of WHAT to remind and WHOM
// lives in the sweeper; this class only decides WHEN.
internal sealed class UnclosedOccurrenceReminderService : PeriodicWorker
{
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromHours(1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<UnclosedOccurrenceReminderService> _logger;

    public UnclosedOccurrenceReminderService(
        WorkerHeartbeatContext heartbeat,
        IServiceScopeFactory scopeFactory,
        TimeProvider timeProvider,
        ILogger<UnclosedOccurrenceReminderService> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    // Nothing is overdue in the first two hours of a process either way — mirrors
    // OccurrenceTimeoutService's own reasoning for the same field.
    protected override bool RunOnStart => false;

    protected override WorkerPacing Pacing => WorkerPacing.AfterTick;

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sweeper = scope.ServiceProvider.GetRequiredService<UnclosedOccurrenceReminderSweeper>();
        var sent = await sweeper.SweepAsync(_timeProvider.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        if (sent > 0)
            _logger.LogInformation("UnclosedOccurrenceReminder: sent {Count} reminder(s) this sweep.", sent);
    }
}
