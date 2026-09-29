// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Notifications;

// #6233 — the clock around SessionInterestEmailFallbackSweeper; same shape as ParticipantReminderService.
// The decision of WHOM to mail lives in the sweeper; this class only decides WHEN.
internal sealed class SessionInterestEmailFallbackService : PeriodicWorker
{
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(15);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<SessionInterestEmailFallbackService> _logger;

    public SessionInterestEmailFallbackService(
        WorkerHeartbeatContext heartbeat,
        IServiceScopeFactory scopeFactory,
        TimeProvider timeProvider,
        ILogger<SessionInterestEmailFallbackService> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sweeper = scope.ServiceProvider.GetRequiredService<SessionInterestEmailFallbackSweeper>();
        var sent = await sweeper.SweepAsync(_timeProvider.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        if (sent > 0)
            _logger.LogInformation("SessionInterestEmailFallback: requested {Count} email(s) this sweep.", sent);
    }
}
