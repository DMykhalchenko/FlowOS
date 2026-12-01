// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Memberships.Application.Commands;

namespace FlowOS.Web.Memberships;

// #11551 — the clock around ExpireMembershipGiftsHandler. A gift nobody opens would otherwise stay Issued for ever, and its money would never be due back. Not gated by the release flag: a gift already sold
// expires whatever the flag says (D52-X39c — the flag hides only the sale).
internal sealed class MembershipGiftExpiryWorker : PeriodicWorker
{
    // A gift lives for months and cannot be activated once past its date, so an hour's lateness in storing the state is invisible.
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromHours(1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<MembershipGiftExpiryWorker> _logger;

    public MembershipGiftExpiryWorker(
        WorkerHeartbeatContext heartbeat,
        IServiceScopeFactory scopeFactory,
        TimeProvider timeProvider,
        ILogger<MembershipGiftExpiryWorker> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var expired = await scope.ServiceProvider.GetRequiredService<ExpireMembershipGiftsHandler>()
            .HandleAsync(new ExpireMembershipGiftsCommand(_timeProvider.GetUtcNow()), cancellationToken)
            .ConfigureAwait(false);

        if (expired > 0)
            _logger.LogInformation("MembershipGiftExpiry: expired {Count} gift(s) this sweep.", expired);
    }
}
