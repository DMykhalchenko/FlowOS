// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Platform.Application.Audit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Platform.Infrastructure.Audit;

// ADR-0022 §4 — the 24-month retention (OperatorAuditRetention) is enforced by this sweep, not remembered.
// Daily is finer than a two-year window needs; the delete is idempotent, so a failed tick is simply retried.
internal sealed class OperatorAuditRetentionWorker : PeriodicWorker
{
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromDays(1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<OperatorAuditRetentionWorker> _logger;

    public OperatorAuditRetentionWorker(
        WorkerHeartbeatContext heartbeat,
        IServiceScopeFactory scopeFactory,
        ILogger<OperatorAuditRetentionWorker> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var purged = await scope.ServiceProvider.GetRequiredService<PurgeExpiredOperatorAuditEntriesHandler>()
            .HandleAsync(DateTimeOffset.UtcNow, cancellationToken)
            .ConfigureAwait(false);

        if (purged > 0)
            _logger.LogInformation("Purged {Count} operator audit entr(y/ies) past retention.", purged);
    }
}
