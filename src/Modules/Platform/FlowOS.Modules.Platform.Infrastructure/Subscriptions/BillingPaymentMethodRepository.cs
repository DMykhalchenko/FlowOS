// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Merges;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Platform.Infrastructure.Subscriptions;

// Persistence for the platform-billing card-on-file (#3180b/d) over the shared PlatformDbContext. AddAsync
// only tracks the aggregate — the commit is the reconcile handler's single SaveChanges, so a new method,
// the subscription transition, and the dedup row land in one transaction.
public sealed class BillingPaymentMethodRepository : IBillingPaymentMethodRepository
{
    private readonly PlatformDbContext _db;

    public BillingPaymentMethodRepository(PlatformDbContext db) => _db = db;

    public Task AddAsync(BillingPaymentMethod method, CancellationToken cancellationToken)
    {
        _db.BillingPaymentMethods.Add(method);
        return Task.CompletedTask;
    }

    public Task<BillingPaymentMethod?> FindByIdAsync(BillingPaymentMethodId id, CancellationToken cancellationToken)
        => _db.BillingPaymentMethods.FirstOrDefaultAsync(m => m.Id == id, cancellationToken);

    public async Task<IReadOnlyList<BillingPaymentMethod>> GetOfPersonAsync(PlatformActorId person, CancellationToken cancellationToken)
    {
        // The person and every account merged into them, a merge of a merge included.
        var accounts = new HashSet<Guid> { person.Value };
        var survivors = new List<Guid> { person.Value };
        while (survivors.Count > 0)
        {
            var round = survivors;
            var retired = await _db.AccountMerges.AsNoTracking()
                .Where(m => m.Status == AccountMergeStatus.Completed && round.Contains(m.SurvivorAccountId))
                .OrderBy(m => m.CompletedAtUtc)
                .Select(m => m.RetiredAccountId)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            survivors = [.. retired.Where(accounts.Add)];
        }

        // One read per account (a person has one, rarely two or three): a list of the converted saver ids does not translate.
        var cards = new Dictionary<BillingPaymentMethodId, BillingPaymentMethod>();
        foreach (var account in accounts)
        {
            var saver = (PlatformActorId?)new PlatformActorId(account);
            var found = await _db.BillingPaymentMethods
                .Where(m => m.SavedBy == saver
                    || (m.Subject.Kind == SubscriptionSubjectKind.Practitioner && m.Subject.Id == account))
                .OrderBy(m => m.SavedAt)
                .ThenBy(m => m.Id)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            foreach (var card in found)
                cards[card.Id] = card;
        }

        return [.. cards.Values.OrderBy(c => c.SavedAt)];
    }

    public async Task<bool> IsAccountDeletedAsync(PlatformActorId person, CancellationToken cancellationToken)
    {
        // An account merged away lives on as its survivor, through a merge of a merge: the person is deleted when any account on that way is.
        var seen = new HashSet<Guid> { person.Value };
        var current = person.Value;
        while (true)
        {
            var id = current;
            if (await _db.Users.AsNoTracking().AnyAsync(u => u.Id == id && u.DeletedAtUtc != null, cancellationToken).ConfigureAwait(false))
                return true;

            var survivor = await _db.AccountMerges.AsNoTracking()
                .Where(m => m.Status == AccountMergeStatus.Completed && m.RetiredAccountId == id)
                .OrderByDescending(m => m.CompletedAtUtc)
                .Select(m => (Guid?)m.SurvivorAccountId)
                .FirstOrDefaultAsync(cancellationToken)
                .ConfigureAwait(false);
            if (survivor is not { } next || !seen.Add(next))
                return false;
            current = next;
        }
    }
}
