using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FlowOS.BuildingBlocks.Infrastructure.Outbox;

// Ticks the drain. Deliberately thin: everything worth asserting lives in OutboxDrainer, which a test
// can run once and inspect. A worker whose behaviour can only be observed by waiting for its timer is
// a worker whose behaviour nobody actually checks.
public sealed class OutboxDrainWorker : BackgroundService
{
    private static readonly TimeSpan Idle = TimeSpan.FromSeconds(5);
    private const int BatchSize = 100;

    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<OutboxDrainWorker> _logger;

    public OutboxDrainWorker(IServiceScopeFactory scopes, ILogger<OutboxDrainWorker> logger)
    {
        _scopes = scopes;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopes.CreateScope();
                var drainer = scope.ServiceProvider.GetRequiredService<OutboxDrainer>();
                await drainer.DrainAsync(BatchSize, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // A drain that dies takes the product quiet with it — no notification, no projection —
                // and quiet is the one failure mode nobody reports. Log loudly and keep ticking.
                _logger.LogError(ex, "Outbox drain failed; retrying in {Idle}.", Idle);
            }

            await Task.Delay(Idle, stoppingToken).ConfigureAwait(false);
        }
    }
}
