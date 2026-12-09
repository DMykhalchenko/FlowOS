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

public sealed class EfSessionInterestRequestRepository : ISessionInterestRequestRepository
{
    private const string UniqueViolation = "23505";

    private readonly RelationshipsDbContext _db;

    public EfSessionInterestRequestRepository(RelationshipsDbContext db) => _db = db;

    public Task<SessionInterestRequest?> FindAsync(SessionInterestRequestId id, CancellationToken cancellationToken)
        => _db.SessionInterestRequests.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public Task<bool> HasOpenForWindowAsync(
        PlatformActorId student, PlatformActorId practitioner, RequestedWindow window, CancellationToken cancellationToken)
        => _db.SessionInterestRequests.AnyAsync(
            r => r.StudentId == student && r.PractitionerId == practitioner && r.Window == window && r.Status == RequestStatus.Open,
            cancellationToken);

    public Task<int> CountOpenAsync(PlatformActorId student, PlatformActorId practitioner, CancellationToken cancellationToken)
        => _db.SessionInterestRequests.CountAsync(
            r => r.StudentId == student && r.PractitionerId == practitioner && r.Status == RequestStatus.Open,
            cancellationToken);

    public async Task<IReadOnlyList<SessionInterestRequest>> GetOpenForPractitionerAsync(PlatformActorId practitioner, CancellationToken cancellationToken)
        => await _db.SessionInterestRequests.AsNoTracking()
            .Where(r => r.PractitionerId == practitioner && r.Status == RequestStatus.Open && r.AcknowledgedAtUtc == null)
            .OrderByDescending(r => r.RequestedAtUtc) // D52-X63l: newest sent first, a request has no date
            .ThenBy(r => r.Id) // #11449
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<SessionInterestRequest>> GetForStudentAsync(PlatformActorId student, CancellationToken cancellationToken)
        => await _db.SessionInterestRequests.AsNoTracking()
            .Where(r => r.StudentId == student && r.PractitionerId != null && r.Window != null)
            .OrderByDescending(r => r.RequestedAtUtc)
            .ThenBy(r => r.Id) // #11449
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<SessionInterestRequest>> GetOpenOfStudentAsync(PlatformActorId student, CancellationToken cancellationToken)
        => await _db.SessionInterestRequests
            .Where(r => r.StudentId == student && r.Status == RequestStatus.Open)
            .OrderBy(r => r.RequestedAtUtc)
            .ThenBy(r => r.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<SessionInterestRequest>> GetSeekOfStudentAsync(PlatformActorId student, CancellationToken cancellationToken)
        => await _db.SessionInterestRequests.AsNoTracking()
            .Where(r => r.StudentId == student && r.Window == null && r.Status != RequestStatus.Withdrawn)
            .OrderByDescending(r => r.RequestedAtUtc)
            .ThenBy(r => r.Id)
            .Take(SessionInterestRequest.MaxSeekListed)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task AddAsync(SessionInterestRequest request, CancellationToken cancellationToken)
    {
        _db.SessionInterestRequests.Add(request);
        return Task.CompletedTask;
    }

    // The (status, expires_at) read is one ix_session_interest_requests_practitioner_status does not serve — a
    // small Open-only set, so a scan of it is the right cost. expires_at, not requested_at: a renewed request is not due.
    public async Task<IReadOnlyList<SessionInterestRequest>> GetOpenDueAsync(
        DateTimeOffset now, int batchSize, CancellationToken cancellationToken)
    {
        return await _db.SessionInterestRequests
            .Where(r => r.Status == RequestStatus.Open && r.ExpiresAtUtc <= now)
            .OrderBy(r => r.ExpiresAtUtc)
            .ThenBy(r => r.Id)
            .Take(batchSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<bool> TrySaveConcurrentlyAsync(SessionInterestRequest request, CancellationToken cancellationToken)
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
            // Drop only what THIS attempt added (the request's own outbox rows) and detach the request, so
            // whatever commits on this scope next is not poisoned by a Modified row that lost its race.
            foreach (var added in _db.ChangeTracker.Entries()
                         .Where(e => e.State == EntityState.Added && !before.Contains(e.Entity))
                         .ToList())
                added.State = EntityState.Detached;

            _db.Entry(request).State = EntityState.Detached;
            return false;
        }
    }

    // INV-REL-008's second half: the handler's check is check-then-act, so the loser of a race reaches the
    // index. Translate THAT index's refusal — matched by name, never by the bare SQLSTATE — into the same
    // error the check raises, so the application layer never learns what a 23505 is.
    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException ex) when (
            ex.InnerException is PostgresException { SqlState: UniqueViolation } pg &&
            pg.ConstraintName == SessionInterestRequestConfiguration.OpenWindowUniqueIndex)
        {
            throw new InvalidOperationException(DomainErrorCodes.Relationships.DuplicateInterestRequest, ex);
        }
    }
}
