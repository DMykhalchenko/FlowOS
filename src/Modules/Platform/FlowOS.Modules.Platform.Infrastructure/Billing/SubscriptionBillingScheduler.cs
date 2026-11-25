// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Platform.Application.Billing;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Platform.Infrastructure.Billing;

// The renewal scheduler + trial-lapse worker (#3180f) — the background half that actually FIRES platform-
// billing charges. Modelled on OccurrenceTimeoutService: a timer sweep, a fresh DI scope PER item so one
// charge's transaction and failures cannot poison another's, and cancellation that a stopping host honours.
//
// Two sweeps:
//  • charge — due subjects (FindDueForChargeAsync already excludes armed rows) each get a renewal/conversion
//    token charge via InitiateSubscriptionChargeHandler (which arms the in-flight marker BEFORE the POST).
//    The authoritative result lands later on the webhook; a transport error leaves the charge in-flight and
//    does NOT dun.
//  • expire-trial — no-card trials past their end lapse via ExpireTrial (no provider call). The due query is
//    race-guarded (no card ⇒ not armed) and the per-item handler re-checks after re-load, so a trial that
//    acquired a card between query and apply is never lapsed out from under an in-flight convert charge (#3214).
//
// Assumes a SINGLE scheduler instance (one web host in the modular monolith). If a future deploy runs two,
// two sweeps could both arm the same row between load and save; BeginCharge's persist-before-POST narrows
// but does not fully close that — an xmin concurrency token on Subscription would; deferred with the
// multi-instance deploy that would need it.
internal sealed class SubscriptionBillingScheduler : PeriodicWorker
{
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(5);
    // How long an in-flight charge waits for its webhook before the stuck sweep re-queries its status (#3216):
    // comfortably beyond normal callback latency, well under the +1d dunning cadence, so a lost callback
    // self-heals the same hour.
    private static readonly TimeSpan ReconciliationTimeout = TimeSpan.FromMinutes(30);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<SubscriptionBillingScheduler> _logger;

    public SubscriptionBillingScheduler(
        WorkerHeartbeatContext heartbeat,
        IServiceScopeFactory scopeFactory,
        ILogger<SubscriptionBillingScheduler> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    // Charging on the first tick of every process start would make a deploy the trigger, not the due
    // date; it has always waited one interval and keeps doing so.
    protected override bool RunOnStart => false;

    // Three sweeps per tick, each making provider calls per item — the gap between cycles is measured
    // after the work, as it was before, so a slow sweep cannot be followed immediately by another.
    protected override WorkerPacing Pacing => WorkerPacing.AfterTick;

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await RunChargeSweepAsync(cancellationToken).ConfigureAwait(false);
        await RunExpireTrialSweepAsync(cancellationToken).ConfigureAwait(false);
        await RunStuckSweepAsync(cancellationToken).ConfigureAwait(false);
        await RunFinalizeCancellationSweepAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task RunChargeSweepAsync(CancellationToken cancellationToken)
    {
        var subjects = await SnapshotAsync(
            (repo, now) => repo.FindDueForChargeAsync(now, cancellationToken), cancellationToken).ConfigureAwait(false);

        foreach (var subject in subjects)
        {
            try
            {
                await using var scope = _scopeFactory.CreateAsyncScope();
                var handler = scope.ServiceProvider.GetRequiredService<InitiateSubscriptionChargeHandler>();
                var outcome = await handler.HandleAsync(new InitiateSubscriptionChargeCommand(subject), cancellationToken).ConfigureAwait(false);

                if (outcome == ChargeInitiationOutcome.TransportError)
                    _logger.LogWarning("Billing charge for {Kind}:{Id} hit a transport error — left in-flight for reconciliation", subject.Kind, subject.Id);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // One subject's failure must not abort the sweep for the rest.
                _logger.LogWarning(ex, "Failed to initiate billing charge for {Kind}:{Id}", subject.Kind, subject.Id);
            }
        }
    }

    private async Task RunExpireTrialSweepAsync(CancellationToken cancellationToken)
    {
        var subjects = await SnapshotAsync(
            (repo, now) => repo.FindTrialsToExpireAsync(now, cancellationToken), cancellationToken).ConfigureAwait(false);

        foreach (var subject in subjects)
        {
            try
            {
                await using var scope = _scopeFactory.CreateAsyncScope();
                var repo = scope.ServiceProvider.GetRequiredService<ISubscriptionRepository>();
                var subscription = await repo.FindBySubjectAsync(subject, cancellationToken).ConfigureAwait(false);
                if (subscription is null)
                    continue;

                // Re-check the race guard after re-load: a trial that acquired a card (or an in-flight charge)
                // between the snapshot and now must NOT be lapsed — its convert charge owns the outcome (#3214).
                if (subscription.Status != SubscriptionStatus.Trialing
                    || subscription.PaymentMethodId is not null
                    || subscription.ChargeInitiatedAt is not null)
                    continue;

                subscription.ExpireTrial(DateTimeOffset.UtcNow);
                await repo.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Failed to expire trial for {Kind}:{Id}", subject.Kind, subject.Id);
            }
        }
    }

    // Finalizes a scheduled cancellation (#4482) once the current period/trial has actually ended — the
    // ONLY place Cancel() is called for a subject who asked to leave (RequestSubscriptionCancellationHandler
    // itself only calls ScheduleCancellation, so access is never cut short of what was paid for).
    internal async Task RunFinalizeCancellationSweepAsync(CancellationToken cancellationToken)
    {
        var subjects = await SnapshotAsync(
            (repo, now) => repo.FindDueForCancellationAsync(now, cancellationToken), cancellationToken).ConfigureAwait(false);

        foreach (var subject in subjects)
        {
            try
            {
                await using var scope = _scopeFactory.CreateAsyncScope();
                var repo = scope.ServiceProvider.GetRequiredService<ISubscriptionRepository>();
                var subscription = await repo.FindBySubjectAsync(subject, cancellationToken).ConfigureAwait(false);
                if (subscription is null || !subscription.CancelRequested)
                    continue;

                // Re-check after re-load (same shape as the trial-expire sweep, #3214): a charge that
                // slipped in between the snapshot and now must not be clobbered by a cancel underneath it.
                var now = DateTimeOffset.UtcNow;
                var stillDue = subscription.Status switch
                {
                    SubscriptionStatus.Trialing => subscription.TrialEndsAt <= now,
                    SubscriptionStatus.Active => subscription.CurrentPeriodEndsAt <= now,
                    _ => false,
                };
                if (!stillDue || subscription.ChargeInitiatedAt is not null)
                    continue;

                subscription.Cancel(now);
                await repo.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Failed to finalize scheduled cancellation for {Kind}:{Id}", subject.Kind, subject.Id);
            }
        }
    }

    // Settles charges whose webhook result never arrived (#3216): re-query the provider's status for each and
    // feed the result through the reconcile core — never a re-charge. A status query that itself errors leaves
    // the charge in-flight for the next sweep.
    private async Task RunStuckSweepAsync(CancellationToken cancellationToken)
    {
        var subjects = await SnapshotAsync(
            (repo, now) => repo.FindStuckInFlightAsync(now - ReconciliationTimeout, cancellationToken), cancellationToken).ConfigureAwait(false);

        foreach (var subject in subjects)
        {
            try
            {
                await using var scope = _scopeFactory.CreateAsyncScope();
                var handler = scope.ServiceProvider.GetRequiredService<ResolveStuckChargeHandler>();
                await handler.HandleAsync(new ResolveStuckChargeCommand(subject), cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Failed to resolve stuck billing charge for {Kind}:{Id}", subject.Kind, subject.Id);
            }
        }
    }

    // Reads the due set in its own scope and returns just the subjects — each item is then re-loaded and
    // acted on in a fresh per-item scope, so the snapshot query never shares a DbContext with the mutations.
    private async Task<IReadOnlyList<SubscriptionSubject>> SnapshotAsync(
        Func<ISubscriptionRepository, DateTimeOffset, Task<IReadOnlyList<Subscription>>> query, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<ISubscriptionRepository>();
        var subscriptions = await query(repo, DateTimeOffset.UtcNow).ConfigureAwait(false);
        return subscriptions.Select(s => s.Subject).ToList();
    }
}
