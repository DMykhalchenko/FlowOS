// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Relationships.Application.Commands;

namespace FlowOS.Web.Relationships;

// DEC-422 item 7 (D52-V4, D52-X7b, D52-X7c) — the clock around OfferContactOnceHandler and ExpireContactOffersHandler, and the one-time backfill with it: the first ticks offer to every old profile the aggregate says is eligible, and a profile once offered is never found
// again. It puts a row into the feed of every such account, so it does nothing while Release.Account.ContactOfferOnce is off. Registered with a heartbeat (WorkerHeartbeatCoverageGuardTests).
internal sealed class ContactOfferWorker : PeriodicWorker
{
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(30);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;
    private readonly IReleaseFlagGate _flags;
    private readonly ILogger<ContactOfferWorker> _logger;

    public ContactOfferWorker(
        WorkerHeartbeatContext heartbeat,
        IServiceScopeFactory scopeFactory,
        TimeProvider timeProvider,
        IReleaseFlagGate flags,
        ILogger<ContactOfferWorker> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _timeProvider = timeProvider;
        _flags = flags;
        _logger = logger;
    }

    // A sweep that throws must not kill the worker; the work is idempotent, an offered profile is not found again.
    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        if (!_flags.IsEnabled(ReleaseFlags.AccountContactOfferOnce))
            return;

        await using var scope = _scopeFactory.CreateAsyncScope();
        var now = _timeProvider.GetUtcNow();
        var offered = await scope.ServiceProvider.GetRequiredService<OfferContactOnceHandler>().HandleAsync(new OfferContactOnceCommand(now), cancellationToken).ConfigureAwait(false);
        var expired = await scope.ServiceProvider.GetRequiredService<ExpireContactOffersHandler>().HandleAsync(new ExpireContactOffersCommand(now), cancellationToken).ConfigureAwait(false);

        if (offered > 0 || expired > 0)
            _logger.LogInformation("ContactOffer: offered the one-time contact offer to {Offered} profile(s) and let {Expired} lapse this sweep.", offered, expired);
    }
}
