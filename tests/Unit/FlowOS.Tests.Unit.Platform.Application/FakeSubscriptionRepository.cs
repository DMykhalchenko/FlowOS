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

    public Task AddAsync(Subscription subscription, CancellationToken cancellationToken)
    {
        _stored.Add(subscription);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveCount++;
        return Task.CompletedTask;
    }
}
