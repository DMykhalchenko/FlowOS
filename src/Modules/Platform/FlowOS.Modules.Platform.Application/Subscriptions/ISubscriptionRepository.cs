using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Modules.Platform.Application.Subscriptions;

// Persistence for the Pro Subscription aggregate (#3178). Keyed by the discriminated subject — the
// entitlement gate (#3179) and the billing lifecycle (#3180) both resolve a subject's subscription
// through this one port. A null result means the subject has NO subscription, i.e. the free/core product.
public interface ISubscriptionRepository
{
    Task<Subscription?> FindBySubjectAsync(SubscriptionSubject subject, CancellationToken cancellationToken);

    Task AddAsync(Subscription subscription, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
