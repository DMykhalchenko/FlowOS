// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Memberships.Application.Commands;

namespace FlowOS.Web.Memberships;

// #12603 — the clock around ExpireTeacherGiftsHandler. A gift nobody opens would otherwise stay Issued for ever. Not gated by the release flag: a gift already sold
// must run its course.
internal sealed class TeacherGiftExpiryWorker : PeriodicWorker
{
    // Gifts are good for months; an hour's lateness is invisible.
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromHours(1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<TeacherGiftExpiryWorker> _logger;

    public TeacherGiftExpiryWorker(
        WorkerHeartbeatContext heartbeat,
        IServiceScopeFactory scopeFactory,
        TimeProvider timeProvider,
        ILogger<TeacherGiftExpiryWorker> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var expired = await scope.ServiceProvider.GetRequiredService<ExpireTeacherGiftsHandler>()
            .HandleAsync(new ExpireTeacherGiftsCommand(_timeProvider.GetUtcNow()), cancellationToken)
            .ConfigureAwait(false);

        if (expired > 0)
            _logger.LogInformation("TeacherGiftExpiry: expired {Count} unactivated gift(s) this sweep.", expired);
    }
}
