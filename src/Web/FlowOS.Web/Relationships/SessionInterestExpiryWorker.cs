// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Relationships.Application.Commands;

namespace FlowOS.Web.Relationships;

// #6234 — the clock around ExpireSessionInterestRequestsHandler. A request whose window has passed and that
// nobody answered would otherwise stay Open forever: it keeps counting against the spam cap (INV-REL-010)
// and keeps showing as pending. A background job, not "lazily when someone next looks" — the same reason
// WaitlistPromotionExpiryWorker gives, since a request nobody opens would never close.
//
// No notification on expiry: whether the student is told is left to the inbox/status surface (#6227).
internal sealed class SessionInterestExpiryWorker : PeriodicWorker
{
    // A window is a moment, not a deadline anyone acts on to the minute; the sweep only has to close what is
    // already in the past, and is one bounded read that returns nothing almost every time.
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(15);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<SessionInterestExpiryWorker> _logger;

    public SessionInterestExpiryWorker(
        WorkerHeartbeatContext heartbeat,
        IServiceScopeFactory scopeFactory,
        TimeProvider timeProvider,
        ILogger<SessionInterestExpiryWorker> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    // A sweep that throws must not kill the worker — PeriodicWorker records a failed tick and the next tick
    // is a full retry; the work is idempotent, a request already expired simply is not found again.
    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var expire = scope.ServiceProvider.GetRequiredService<ExpireSessionInterestRequestsHandler>();
        var expired = await expire
            .HandleAsync(new ExpireSessionInterestRequestsCommand(_timeProvider.GetUtcNow()), cancellationToken)
            .ConfigureAwait(false);

        if (expired > 0)
            _logger.LogInformation("SessionInterestExpiry: expired {Count} request(s) this sweep.", expired);
    }
}
