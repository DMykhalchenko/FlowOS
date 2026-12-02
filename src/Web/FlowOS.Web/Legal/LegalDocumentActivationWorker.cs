// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.ContentHub.Application.Commands;

namespace FlowOS.Web.Legal;

// DEC-304 item 3 (#7558) — the clock around ActivateAnnouncedLegalDocumentsHandler. An announced version has a date of effect at least
// fourteen days after the announcement; at that date it becomes the instrument in force. A background job, not «when someone next
// reads the page»: a version nobody opens would otherwise stay announced while people are bound by it.
internal sealed class LegalDocumentActivationWorker : PeriodicWorker
{
    // Dates are whole days of the operator's choosing; ten minutes of lateness is invisible and the sweep is one bounded read that
    // returns nothing on almost every tick.
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(10);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<LegalDocumentActivationWorker> _logger;

    public LegalDocumentActivationWorker(
        WorkerHeartbeatContext heartbeat,
        IServiceScopeFactory scopeFactory,
        TimeProvider timeProvider,
        ILogger<LegalDocumentActivationWorker> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    // A sweep that throws must not kill the worker; an activated version is not found again.
    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var activate = scope.ServiceProvider.GetRequiredService<ActivateAnnouncedLegalDocumentsHandler>();
        var activated = await activate
            .HandleAsync(new ActivateAnnouncedLegalDocumentsCommand(_timeProvider.GetUtcNow()), cancellationToken)
            .ConfigureAwait(false);

        if (activated > 0)
            _logger.LogInformation("LegalDocumentActivation: activated {Count} announced version(s) this sweep.", activated);
    }
}
