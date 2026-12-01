// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Web.Account;
using Microsoft.Extensions.Options;

namespace FlowOS.Web.Seeding;

// FlowOS#11048, layer 3 — the clock around StandGenerationPurge: it looks once an hour and purges on Sunday between 03:00 and 04:00 UTC, once. It is registered everywhere (the heartbeat guard finds a
// worker by type) and does nothing unless the verification stand is on and the host is not Production; WHAT is erased lives in the purge, this class only decides WHEN.
internal sealed class StandGenerationPurgeService : PeriodicWorker
{
    internal static readonly TimeSpan CheckInterval = TimeSpan.FromHours(1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;
    private readonly bool _active;
    private DateOnly? _lastPurgeDay;

    public StandGenerationPurgeService(WorkerHeartbeatContext heartbeat, IServiceScopeFactory scopeFactory, TimeProvider timeProvider,
        IOptions<VerificationStandOptions> stand, Microsoft.Extensions.Hosting.IHostEnvironment environment, ILogger<StandGenerationPurgeService> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _timeProvider = timeProvider;
        _active = stand.Value.Enabled && !environment.IsProduction();
    }

    protected override bool RunOnStart => false;

    internal static bool IsPurgeHour(DateTimeOffset now) =>
        now.UtcDateTime is { DayOfWeek: DayOfWeek.Sunday, Hour: 3 };

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        if (!_active)
            return;

        var now = _timeProvider.GetUtcNow();
        var day = DateOnly.FromDateTime(now.UtcDateTime);
        if (!IsPurgeHour(now) || _lastPurgeDay == day)
            return;

        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<StandGenerationPurge>().PurgeAsync(cancellationToken).ConfigureAwait(false);
        _lastPurgeDay = day;
    }
}
