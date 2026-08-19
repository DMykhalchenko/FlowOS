// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Telegram.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Telegram.Infrastructure;

internal sealed class TelegramProcessedUpdateCleanupService : PeriodicWorker
{
    internal static readonly TimeSpan CleanupInterval = TimeSpan.FromHours(6);
    private static readonly TimeSpan Retention = TimeSpan.FromHours(24);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<TelegramProcessedUpdateCleanupService> _logger;

    public TelegramProcessedUpdateCleanupService(
        WorkerHeartbeatContext heartbeat,
        IServiceScopeFactory scopeFactory,
        ILogger<TelegramProcessedUpdateCleanupService> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    // Retention is 24h, so nothing is expired in the first six hours of a process either way — the
    // cleanup has always waited one interval before its first run and keeps doing so.
    protected override bool RunOnStart => false;

    protected override WorkerPacing Pacing => WorkerPacing.AfterTick;

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        var cutoff = DateTimeOffset.UtcNow - Retention;

        await using var scope = _scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TelegramDbContext>();

        var deleted = await db.TelegramProcessedUpdates
            .Where(x => x.ProcessedAt < cutoff)
            .ExecuteDeleteAsync(cancellationToken);

        if (deleted > 0)
            _logger.LogInformation("Deleted {Count} expired Telegram processed-update records", deleted);
    }
}
