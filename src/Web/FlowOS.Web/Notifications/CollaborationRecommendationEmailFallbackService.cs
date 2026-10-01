// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Notifications;

// #6777 — the clock around CollaborationRecommendationEmailFallbackSweeper; same shape as
// SessionInterestEmailFallbackService. The decision of WHOM to mail lives in the sweeper; this class only decides WHEN.
internal sealed class CollaborationRecommendationEmailFallbackService : PeriodicWorker
{
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(15);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<CollaborationRecommendationEmailFallbackService> _logger;

    public CollaborationRecommendationEmailFallbackService(
        WorkerHeartbeatContext heartbeat,
        IServiceScopeFactory scopeFactory,
        TimeProvider timeProvider,
        ILogger<CollaborationRecommendationEmailFallbackService> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sweeper = scope.ServiceProvider.GetRequiredService<CollaborationRecommendationEmailFallbackSweeper>();
        var sent = await sweeper.SweepAsync(_timeProvider.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        if (sent > 0)
            _logger.LogInformation("CollaborationRecommendationEmailFallback: requested {Count} email(s) this sweep.", sent);
    }
}
