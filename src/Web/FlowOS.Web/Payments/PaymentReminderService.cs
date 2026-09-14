// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Payments;

// #5625 — the clock around PaymentReminderSweeper. Same shape as PaymentExpiryWorker / UnclosedOccurrence
// ReminderService: a thin timer around a scoped sweeper, resolved from a fresh child scope every tick (this
// is a hosted service with no circuit). The decision of WHAT to remind and WHOM lives in the sweeper; this
// class only decides WHEN.
internal sealed class PaymentReminderService : PeriodicWorker
{
    // Same cadence as PaymentExpiryWorker/MonobankInvoiceReconciliationWorker — frequent enough that the
    // 1-hour first-reminder mark is caught within one tick of crossing it, cheap because most ticks find
    // nothing due.
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(15);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<PaymentReminderService> _logger;

    public PaymentReminderService(
        WorkerHeartbeatContext heartbeat,
        IServiceScopeFactory scopeFactory,
        TimeProvider timeProvider,
        ILogger<PaymentReminderService> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sweeper = scope.ServiceProvider.GetRequiredService<PaymentReminderSweeper>();
        var sent = await sweeper.SweepAsync(_timeProvider.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        if (sent > 0)
            _logger.LogInformation("PaymentReminder: sent {Count} checkout-abandoned reminder(s) this sweep.", sent);
    }
}
