using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Tests.Unit.Platform.Application;

// Backs FindBySubjectAsync from the same store AddAsync writes to, so idempotency is exercised for real:
// a subject added in one call is found on the next, exactly as the EF repository behaves once committed.
internal sealed class FakeSubscriptionRepository : ISubscriptionRepository
{
    private readonly List<Subscription> _stored = [];

    public IReadOnlyList<Subscription> Stored => _stored;
    public int SaveCount { get; private set; }

    public FakeSubscriptionRepository(params Subscription[] seeded) => _stored.AddRange(seeded);

    public Task<Subscription?> FindBySubjectAsync(SubscriptionSubject subject, CancellationToken cancellationToken)
        => Task.FromResult(_stored.FirstOrDefault(s => s.Subject == subject));

    public Task<IReadOnlyList<Subscription>> FindDueForChargeAsync(DateTimeOffset now, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<Subscription>>(_stored
            .Where(s => s.ChargeInitiatedAt is null
                && ((s.Status == SubscriptionStatus.Trialing && s.TrialEndsAt <= now && s.PaymentMethodId is not null)
                    || (s.Status is SubscriptionStatus.Active or SubscriptionStatus.PastDue
                        && s.NextChargeAt <= now && s.PaymentMethodId is not null)))
            .ToList());

    public Task<IReadOnlyList<Subscription>> FindStuckInFlightAsync(DateTimeOffset cutoff, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<Subscription>>(_stored
            .Where(s => s.ChargeInitiatedAt is not null && s.ChargeInitiatedAt <= cutoff)
            .ToList());

    public Task<IReadOnlyList<Subscription>> FindTrialsToExpireAsync(DateTimeOffset now, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<Subscription>>(_stored
            .Where(s => s.Status == SubscriptionStatus.Trialing && s.TrialEndsAt <= now
                && s.PaymentMethodId is null && s.ChargeInitiatedAt is null)
            .ToList());

    public Task<IReadOnlyList<Subscription>> FindCardedEndingBetweenAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<Subscription>>(_stored
            .Where(s => s.PaymentMethodId is not null
                && ((s.Status == SubscriptionStatus.Active && s.CurrentPeriodEndsAt > from && s.CurrentPeriodEndsAt <= to)
                    || (s.Status == SubscriptionStatus.Trialing && s.TrialEndsAt > from && s.TrialEndsAt <= to)))
            .ToList());

    public Task<IReadOnlyList<Subscription>> FindDueForCancellationAsync(DateTimeOffset now, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<Subscription>>(_stored
            .Where(s => s.CancelRequested
                && ((s.Status == SubscriptionStatus.Trialing && s.TrialEndsAt <= now)
                    || (s.Status == SubscriptionStatus.Active && s.CurrentPeriodEndsAt <= now)))
            .ToList());

    public Task<IReadOnlyList<Subscription>> ListAllAsync(int limit, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<Subscription>>(_stored
            .OrderByDescending(s => s.StartedAt)
            .Take(limit)
            .ToList());

    public Task<IReadOnlyDictionary<SubscriptionStatus, int>> CountByStatusAsync(CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyDictionary<SubscriptionStatus, int>>(
            _stored.GroupBy(s => s.Status).ToDictionary(g => g.Key, g => g.Count()));

    public Task<IReadOnlyList<Subscription>> FindWithCheckoutVisitorOfAsync(PlatformActorId buyer, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Subscription>>(_stored.Where(s => s.CheckoutBuyerId == buyer).ToList());

    public Task AddAsync(Subscription subscription, CancellationToken cancellationToken)
    {
        _stored.Add(subscription);
        return Task.CompletedTask;
    }

    // #12370 — the next saves are refused as the real repository refuses a lost race: nothing staged survives, and the next load
    // returns the row the winner committed.
    private readonly Queue<(Subscription Winner, Action? RollBack)> _conflicts = new();

    public void LoseNextSaveTo(Subscription winner, Action? rollBack = null) => _conflicts.Enqueue((winner, rollBack));

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        if (_conflicts.TryDequeue(out var conflict))
        {
            _stored[_stored.FindIndex(s => s.Subject == conflict.Winner.Subject)] = conflict.Winner;
            conflict.RollBack?.Invoke();
            throw new InvalidOperationException(SubscriptionConflict.Code);
        }

        SaveCount++;
        return Task.CompletedTask;
    }

    // Mirrors the real repository's WHERE-guarded UPDATE (#5192): only the row still carrying THIS exact
    // order_id in flight gets the write, so a test can arm the race (clear the marker first, e.g. via
    // Renew/RecordChargeFailure) and assert the write is silently skipped.
    public Task RecordAcquirerReferenceIfStillInFlightAsync(
        SubscriptionSubject subject, string orderId, string acquirerReference, CancellationToken cancellationToken)
    {
        var match = _stored.FirstOrDefault(s => s.Subject == subject && s.PendingChargeOrderId == orderId);
        match?.RecordAcquirerReference(acquirerReference);
        return Task.CompletedTask;
    }
}
