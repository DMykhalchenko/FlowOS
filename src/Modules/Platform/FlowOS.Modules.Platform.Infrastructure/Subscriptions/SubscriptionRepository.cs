using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Platform.Infrastructure.Subscriptions;

public sealed class SubscriptionRepository : ISubscriptionRepository
{
    private readonly PlatformDbContext _db;
    public SubscriptionRepository(PlatformDbContext db) => _db = db;

    // Query by the subject's components, not by VO equality: EF translates the two comparisons to the
    // subject_kind/subject_id columns backed by uq_subscriptions_subject.
    public Task<Subscription?> FindBySubjectAsync(SubscriptionSubject subject, CancellationToken cancellationToken)
        => _db.Subscriptions.FirstOrDefaultAsync(
            s => s.Subject.Kind == subject.Kind && s.Subject.Id == subject.Id, cancellationToken);

    public Task AddAsync(Subscription subscription, CancellationToken cancellationToken)
    {
        _db.Subscriptions.Add(subscription);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
