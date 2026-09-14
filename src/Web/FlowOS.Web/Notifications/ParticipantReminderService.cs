// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Notifications;

// #5623 — the clock around ParticipantReminderSweeper. Same shape as ClassLifecycleService /
// UnclosedOccurrenceReminderService (#5624): a thin timer around a scoped sweeper, resolved from a fresh
// child scope every tick (this is a hosted service with no circuit). The decision of WHAT to remind and
// WHOM lives in the sweeper; this class only decides WHEN.
internal sealed class ParticipantReminderService : PeriodicWorker
{
    // Must stay narrower than ParticipantReminderSweeper.WindowWidth (30m) so consecutive sweeps overlap —
    // a slot starting between two ticks must still fall inside the NEXT tick's window. The correlation-key
    // dedup in the sweeper is what makes that overlap safe rather than duplicative.
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(15);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ParticipantReminderService> _logger;

    public ParticipantReminderService(
        WorkerHeartbeatContext heartbeat,
        IServiceScopeFactory scopeFactory,
        TimeProvider timeProvider,
        ILogger<ParticipantReminderService> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sweeper = scope.ServiceProvider.GetRequiredService<ParticipantReminderSweeper>();
        var sent = await sweeper.SweepAsync(_timeProvider.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        if (sent > 0)
            _logger.LogInformation("ParticipantReminder: sent {Count} reminder(s) this sweep.", sent);
    }
}
