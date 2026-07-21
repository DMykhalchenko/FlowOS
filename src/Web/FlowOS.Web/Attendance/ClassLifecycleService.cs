using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FlowOS.Web.Attendance;

// #3142 — the clock. A thin timer around ClassLifecycleSweeper: every PollInterval it opens a fresh child
// scope (never the request/circuit's — this is a hosted service with no circuit) and runs one sweep. The
// decision of WHAT to open lives in the sweeper; this class only decides WHEN. Mirrors
// WaitlistPromotionExpiryWorker (#2602), the precedent for a Web-hosted, multi-module timer.
internal sealed class ClassLifecycleService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ClassLifecycleOptions _options;
    private readonly ILogger<ClassLifecycleService> _logger;

    public ClassLifecycleService(
        IServiceScopeFactory scopeFactory,
        TimeProvider timeProvider,
        IOptions<ClassLifecycleOptions> options,
        ILogger<ClassLifecycleService> logger)
    {
        _scopeFactory = scopeFactory;
        _timeProvider = timeProvider;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(_options.PollInterval);
        do
        {
            try
            {
                await using var scope = _scopeFactory.CreateAsyncScope();
                var sweeper = scope.ServiceProvider.GetRequiredService<ClassLifecycleSweeper>();
                var opened = await sweeper.SweepAsync(_timeProvider.GetUtcNow(), stoppingToken).ConfigureAwait(false);
                if (opened > 0)
                    _logger.LogInformation("ClassLifecycle: auto-opened {Count} occurrence(s) this sweep.", opened);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                // One bad sweep must not kill the timer — the next tick tries again (WaitlistPromotionExpiryWorker
                // pattern). A slot that failed to open this tick is re-considered next tick (still no occurrence).
                _logger.LogError(ex, "ClassLifecycle: sweep failed; will retry on the next tick.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
    }
}
