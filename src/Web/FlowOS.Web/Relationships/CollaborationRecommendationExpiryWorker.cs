// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Relationships.Application.Commands;

namespace FlowOS.Web.Relationships;

// #6776 — the clock around ExpireCollaborationRecommendationsHandler. An unanswered recommendation would
// otherwise hold the recommender's dedup slot and their per-recipient cap forever, so it lapses after
// CollaborationRecommendation.OpenLifetime. A background job, not "lazily when someone next looks", for the
// reason SessionInterestExpiryWorker gives: a row nobody opens would never close.
//
// No notification on expiry — an unanswered signal lapsing is not news to either party.
internal sealed class CollaborationRecommendationExpiryWorker : PeriodicWorker
{
    // The lifetime is seven days; an hour's lateness is invisible and the sweep is one bounded read that returns
    // nothing almost every time.
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromHours(1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<CollaborationRecommendationExpiryWorker> _logger;

    public CollaborationRecommendationExpiryWorker(
        WorkerHeartbeatContext heartbeat,
        IServiceScopeFactory scopeFactory,
        TimeProvider timeProvider,
        ILogger<CollaborationRecommendationExpiryWorker> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    // A sweep that throws must not kill the worker; the work is idempotent, an expired row is not found again.
    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var expire = scope.ServiceProvider.GetRequiredService<ExpireCollaborationRecommendationsHandler>();
        var expired = await expire
            .HandleAsync(new ExpireCollaborationRecommendationsCommand(_timeProvider.GetUtcNow()), cancellationToken)
            .ConfigureAwait(false);

        if (expired > 0)
            _logger.LogInformation("CollaborationRecommendationExpiry: expired {Count} recommendation(s) this sweep.", expired);
    }
}
