// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Platform.Infrastructure.Subscriptions;

public sealed class SubscriptionRepository : ISubscriptionRepository
{
    private readonly PlatformDbContext _db;
    public SubscriptionRepository(PlatformDbContext db) => _db = db;

    // #6243 — every load brings two owned collections, AcceptedTerms and Invoices, and SINGLE query is a
    // deliberate choice for them, not EF's default by omission. The join returns AcceptedTerms x Invoices
    // rows per subscription — two documents per contract times one invoice per bank-transfer period —
    // which stays in the low hundreds even for a subscriber invoiced monthly for years.
    // What a split load would cost instead is the snapshot: this is the money aggregate, and a settlement
    // confirmed between the split statements could hand a caller a subscription whose Status predates the
    // invoice it is looking at. The row version (#12370) refuses such a caller's save, not its read.
    private IQueryable<Subscription> Aggregates => _db.Subscriptions.AsSingleQuery();

    // Query by the subject's components, not by VO equality: EF translates the two comparisons to the
    // subject_kind/subject_id columns backed by uq_subscriptions_subject.
    public Task<Subscription?> FindBySubjectAsync(SubscriptionSubject subject, CancellationToken cancellationToken)
        => Aggregates.FirstOrDefaultAsync(
            s => s.Subject.Kind == subject.Kind && s.Subject.Id == subject.Id, cancellationToken);

    public async Task<IReadOnlyList<Subscription>> FindWithCheckoutVisitorOfAsync(PlatformActorId buyer, CancellationToken cancellationToken)
        => await Aggregates // order-free: every row is cleared, none is listed
            .Where(s => s.CheckoutBuyerId == buyer).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Subscription>> FindDueForChargeAsync(DateTimeOffset now, CancellationToken cancellationToken)
        => await Aggregates
            .Where(s => s.ChargeInitiatedAt == null
                // #5985/DEC-140 — an operator-held row is never swept, reversible-hold shape: excluded here,
                // not by clearing NextChargeAt (Subscription.StopDunning's own comment explains why).
                && s.DunningHeldAt == null
                && ((s.Status == SubscriptionStatus.Trialing && s.TrialEndsAt <= now && s.PaymentMethodId != null)
                    || ((s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.PastDue)
                        && s.NextChargeAt <= now && s.PaymentMethodId != null)))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Subscription>> FindStuckInFlightAsync(DateTimeOffset cutoff, CancellationToken cancellationToken)
        => await Aggregates
            .Where(s => s.ChargeInitiatedAt != null && s.ChargeInitiatedAt <= cutoff)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    // No-card trials to lapse. The race guard (#3214): PaymentMethodId == null already excludes any carded
    // trial (and therefore any armed one, since BeginCharge needs a card), so a paid convert-charge in flight
    // is never lapsed out from under its callback; the ChargeInitiatedAt == null clause states that invariant
    // explicitly. The per-item handler re-checks the same predicate after re-load to close the query→apply gap.
    public async Task<IReadOnlyList<Subscription>> FindTrialsToExpireAsync(DateTimeOffset now, CancellationToken cancellationToken)
        => await Aggregates
            .Where(s => s.Status == SubscriptionStatus.Trialing
                && s.TrialEndsAt <= now
                && s.PaymentMethodId == null
                && s.ChargeInitiatedAt == null)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Subscription>> FindCardedEndingBetweenAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        => await Aggregates
            .Where(s => s.PaymentMethodId != null
                && ((s.Status == SubscriptionStatus.Active && s.CurrentPeriodEndsAt > from && s.CurrentPeriodEndsAt <= to)
                    || (s.Status == SubscriptionStatus.Trialing && s.TrialEndsAt > from && s.TrialEndsAt <= to)))
            .OrderBy(s => s.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Subscription>> FindDueForCancellationAsync(DateTimeOffset now, CancellationToken cancellationToken)
        => await Aggregates
            .Where(s => s.CancelRequested
                && ((s.Status == SubscriptionStatus.Trialing && s.TrialEndsAt <= now)
                    || (s.Status == SubscriptionStatus.Active && s.CurrentPeriodEndsAt <= now)))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    // Newest first (StartedAt) so a freshly created subscription is at the top of the operator ledger; the page
    // re-groups by discount for display, which is a presentation choice and not this port's business.
    public async Task<IReadOnlyList<Subscription>> ListAllAsync(int limit, CancellationToken cancellationToken)
        => await Aggregates
            .OrderByDescending(s => s.StartedAt)
            .Take(limit)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Subscription>> ListForStudiosAsync(CancellationToken cancellationToken)
        => await _db.Subscriptions.AsNoTracking()
            .Where(s => s.Subject.Kind == SubscriptionSubjectKind.Studio)
            .OrderBy(s => s.StartedAt).ThenBy(s => s.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyDictionary<SubscriptionStatus, int>> CountByStatusAsync(CancellationToken cancellationToken)
    {
        var counts = await _db.Subscriptions.AsNoTracking()
            .GroupBy(s => s.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return counts.ToDictionary(c => c.Status, c => c.Count);
    }

    public Task AddAsync(Subscription subscription, CancellationToken cancellationToken)
    {
        _db.Subscriptions.Add(subscription);
        return Task.CompletedTask;
    }

    // ADR-0029 / #12370 — the loser of a race on one subscription is refused by its row version, and everything staged with it (audit
    // entry, card, callback dedup row) rolls back too; the tracker is cleared so a retry reloads the winner's state.
    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException ex) when (ex.Entries.Any(e => e.Entity is Subscription))
        {
            _db.ChangeTracker.Clear();
            throw new InvalidOperationException(SubscriptionConflict.Code, ex);
        }
    }

    // ExecuteUpdateAsync compiles to ONE SQL UPDATE with the WHERE clause below — the guard and the write
    // are atomic, unlike load-mutate-SaveChangesAsync on a tracked instance loaded before the caller's POST
    // (#5192). A concurrent webhook that cleared PendingChargeOrderId between the POST and this call makes
    // the WHERE match zero rows, so this silently does nothing rather than resurrecting a stale reference.
    public Task RecordAcquirerReferenceIfStillInFlightAsync(
        SubscriptionSubject subject, string orderId, string acquirerReference, CancellationToken cancellationToken)
        => _db.Subscriptions
            .Where(s => s.Subject.Kind == subject.Kind && s.Subject.Id == subject.Id && s.PendingChargeOrderId == orderId)
            .ExecuteUpdateAsync(
                s => s.SetProperty(x => x.PendingChargeAcquirerReference, acquirerReference), cancellationToken);
}
