// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Relationships.Application.Commands;

namespace FlowOS.Web.Relationships;

// DEC-422 item 10 (D52-X7a) — the clock around ExpireContactRequestsHandler. An ask nobody answers lapses after ContactRequest.ExpiresAfter: its row leaves the person's «Потребує дії» (the ContactAskExpired
// handler closes it) and the asker's card reads «запит без відповіді». A background job, not «when someone next looks», for the reason CollaborationRecommendationExpiryWorker gives: a row nobody opens would
// never close. No notification on expiry — an unanswered ask lapsing is not news to either party.
internal sealed class ContactRequestExpiryWorker : PeriodicWorker
{
    // The lifetime is thirty days; an hour's lateness is invisible and the sweep is one bounded read that returns nothing almost every time.
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromHours(1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ContactRequestExpiryWorker> _logger;

    public ContactRequestExpiryWorker(
        WorkerHeartbeatContext heartbeat,
        IServiceScopeFactory scopeFactory,
        TimeProvider timeProvider,
        ILogger<ContactRequestExpiryWorker> logger)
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
        var expire = scope.ServiceProvider.GetRequiredService<ExpireContactRequestsHandler>();
        var expired = await expire
            .HandleAsync(new ExpireContactRequestsCommand(_timeProvider.GetUtcNow()), cancellationToken)
            .ConfigureAwait(false);

        if (expired > 0)
            _logger.LogInformation("ContactRequestExpiry: expired {Count} request(s) this sweep.", expired);
    }
}
