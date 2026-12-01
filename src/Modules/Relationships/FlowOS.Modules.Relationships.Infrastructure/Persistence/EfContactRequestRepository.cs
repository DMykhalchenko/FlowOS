// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence;

public sealed class EfContactRequestRepository : IContactRequestRepository
{
    private const string UniqueViolation = "23505";

    private readonly RelationshipsDbContext _db;

    public EfContactRequestRepository(RelationshipsDbContext db) => _db = db;

    public Task<ContactRequest?> FindAsync(ContactRequestId id, CancellationToken cancellationToken)
        => _db.ContactRequests.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public Task<bool> HasOpenAsync(ContactAskerRef asker, PlatformActorId student, CancellationToken cancellationToken)
        => _db.ContactRequests.AnyAsync(
            r => r.AskerKind == asker.Kind && r.AskerId == asker.Id && r.StudentId == student && r.Status == ContactRequestStatus.Open,
            cancellationToken);

    public async Task<DateTimeOffset?> GetLastDeclinedAtAsync(ContactAskerRef asker, PlatformActorId student, CancellationToken cancellationToken)
        => await _db.ContactRequests.AsNoTracking()
            .Where(r => r.AskerKind == asker.Kind && r.AskerId == asker.Id && r.StudentId == student && r.Status == ContactRequestStatus.Declined)
            .OrderByDescending(r => r.AnsweredAtUtc)
            .Select(r => r.AnsweredAtUtc)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<ContactRequest?> GetLatestForPairAsync(ContactAskerRef asker, PlatformActorId student, CancellationToken cancellationToken)
        => _db.ContactRequests.AsNoTracking()
            .Where(r => r.AskerKind == asker.Kind && r.AskerId == asker.Id && r.StudentId == student)
            .OrderByDescending(r => r.RequestedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<ContactRequest>> GetOpenDueAsync(DateTimeOffset now, int batchSize, CancellationToken cancellationToken)
    {
        var cutoff = now - ContactRequest.ExpiresAfter;
        return await _db.ContactRequests
            .Where(r => r.Status == ContactRequestStatus.Open && r.RequestedAtUtc <= cutoff)
            .OrderBy(r => r.RequestedAtUtc)
            .Take(batchSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    // The same per-row commit as CollaborationRecommendation: the person answering while the sweep holds the row is a lost race, not a failure, and it must not roll back the other rows of the batch.
    public async Task<bool> TrySaveConcurrentlyAsync(ContactRequest request, CancellationToken cancellationToken)
    {
        var before = new HashSet<object>(
            _db.ChangeTracker.Entries().Where(e => e.State == EntityState.Added).Select(e => e.Entity),
            ReferenceEqualityComparer.Instance);

        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            // Drop only what THIS attempt added (the request's own outbox rows) and detach the row, so whatever commits on this scope next is not poisoned by a Modified row that lost its race.
            foreach (var added in _db.ChangeTracker.Entries()
                         .Where(e => e.State == EntityState.Added && !before.Contains(e.Entity))
                         .ToList())
                added.State = EntityState.Detached;

            _db.Entry(request).State = EntityState.Detached;
            return false;
        }
    }

    public async Task<IReadOnlyList<ContactRequest>> GetTrackedForRequesterAsync(PlatformActorId requester, CancellationToken cancellationToken)
        => await _db.ContactRequests
            .Where(r => r.RequestedBy == requester)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task AddAsync(ContactRequest request, CancellationToken cancellationToken)
    {
        _db.ContactRequests.Add(request);
        return Task.CompletedTask;
    }

    // The handler's check is check-then-act, so the loser of a race reaches the index: translate THAT index's refusal — matched by name, never by the bare SQLSTATE — into the error the check raises. Two answers racing to close the
    // same request commit against xmin: the second fails and reads as «already answered», and its event never reaches the outbox.
    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException ex) when (
            ex.InnerException is PostgresException { SqlState: UniqueViolation } pg &&
            pg.ConstraintName == ContactRequestConfiguration.OpenPairUniqueIndex)
        {
            throw new InvalidOperationException(DomainErrorCodes.Relationships.ContactAskAlreadyOpen, ex);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new InvalidOperationException(DomainErrorCodes.Relationships.ContactAskNotOpen, ex);
        }
    }
}
