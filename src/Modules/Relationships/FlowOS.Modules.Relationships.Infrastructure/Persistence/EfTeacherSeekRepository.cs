// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence;

public sealed class EfTeacherSeekRepository : ITeacherSeekRepository
{
    private const string UniqueViolation = "23505";

    private readonly RelationshipsDbContext _db;

    public EfTeacherSeekRepository(RelationshipsDbContext db) => _db = db;

    public Task<TeacherSeekRequest?> FindRequestAsync(TenantId tenantId, TeacherSeekRequestId id, CancellationToken cancellationToken)
        => _db.TeacherSeekRequests.FirstOrDefaultAsync(r => r.TenantId == tenantId && r.Id == id, cancellationToken);

    public Task<TeacherSeekRequest?> FindRequestForAnswerAsync(TeacherSeekRequestId id, CancellationToken cancellationToken)
        => _db.TeacherSeekRequests.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public Task<TeacherSeekRequest?> FindOpenAsync(TenantId tenantId, string discipline, CancellationToken cancellationToken)
        => _db.TeacherSeekRequests.FirstOrDefaultAsync(
            r => r.TenantId == tenantId && r.Discipline == discipline && r.Status == TeacherSeekRequestStatus.Open, cancellationToken);

    public async Task<IReadOnlyList<TeacherSeekRequest>> GetOpenOfSpaceAsync(TenantId tenantId, DateTimeOffset now, CancellationToken cancellationToken)
        => await _db.TeacherSeekRequests.AsNoTracking()
            .Where(r => r.TenantId == tenantId && r.Status == TeacherSeekRequestStatus.Open && r.ExpiresAtUtc > now)
            .OrderByDescending(r => r.PublishedAtUtc)
            .ThenBy(r => r.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<TeacherSeekResponse?> FindResponseAsync(TeacherSeekRequestId requestId, PlatformActorId teacher, CancellationToken cancellationToken)
        => _db.TeacherSeekResponses.FirstOrDefaultAsync(r => r.RequestId == requestId && r.TeacherId == teacher, cancellationToken);

    public async Task<IReadOnlyList<PlatformActorId>> GetRespondersAsync(TenantId tenantId, TeacherSeekRequestId requestId, CancellationToken cancellationToken)
        => await _db.TeacherSeekResponses.AsNoTracking()
            .Where(r => r.TenantId == tenantId && r.RequestId == requestId && r.Kind == TeacherSeekResponseKind.Responded)
            .OrderBy(r => r.AtUtc).ThenBy(r => r.Id)
            .Select(r => r.TeacherId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<TeacherSeekRequest>> GetRespondedRequestsAsync(TenantId tenantId, PlatformActorId teacher, CancellationToken cancellationToken)
        => await _db.TeacherSeekResponses.AsNoTracking()
            .Where(r => r.TenantId == tenantId && r.TeacherId == teacher && r.Kind == TeacherSeekResponseKind.Responded)
            .Join(_db.TeacherSeekRequests.AsNoTracking(), r => r.RequestId, q => q.Id, (_, q) => q)
            .OrderBy(q => q.PublishedAtUtc).ThenBy(q => q.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task AddAsync(TeacherSeekRequest request, CancellationToken cancellationToken)
    {
        _db.TeacherSeekRequests.Add(request);
        return Task.CompletedTask;
    }

    public Task AddAsync(TeacherSeekResponse response, CancellationToken cancellationToken)
    {
        _db.TeacherSeekResponses.Add(response);
        return Task.CompletedTask;
    }

    public async Task<IReadOnlyList<TeacherSeekRequest>> GetOpenAtAsync(DateTimeOffset now, CancellationToken cancellationToken)
        => await _db.TeacherSeekRequests
            .AsNoTracking()
            .Where(r => r.Status == TeacherSeekRequestStatus.Open && r.ExpiresAtUtc > now)
            .OrderBy(r => r.PublishedAtUtc)
            .ThenBy(r => r.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<TeacherSeekRequest>> GetOpenDueAsync(DateTimeOffset now, int batchSize, CancellationToken cancellationToken)
        => await _db.TeacherSeekRequests
            .Where(r => r.Status == TeacherSeekRequestStatus.Open && r.ExpiresAtUtc <= now)
            .OrderBy(r => r.ExpiresAtUtc)
            .ThenBy(r => r.Id)
            .Take(batchSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<bool> TrySaveConcurrentlyAsync(TeacherSeekRequest request, CancellationToken cancellationToken)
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
            // Drop only what THIS attempt added (the request's own outbox rows) and detach the request, so whatever commits on this
            // scope next is not poisoned by a Modified row that lost its race.
            foreach (var added in _db.ChangeTracker.Entries()
                         .Where(e => e.State == EntityState.Added && !before.Contains(e.Entity))
                         .ToList())
                added.State = EntityState.Detached;

            _db.Entry(request).State = EntityState.Detached;
            return false;
        }
    }

    // The handlers' checks are check-then-act, so the loser of a race reaches an index. Translate THAT index's refusal — matched by name,
    // never by the bare SQLSTATE — into the same error the check raises.
    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException ex) when (
            ex.InnerException is PostgresException { SqlState: UniqueViolation } pg &&
            pg.ConstraintName == TeacherSeekRequestConfiguration.OpenDisciplineUniqueIndex)
        {
            throw new InvalidOperationException(DomainErrorCodes.Relationships.TeacherSeekAlreadyOpen, ex);
        }
        catch (DbUpdateException ex) when (
            ex.InnerException is PostgresException { SqlState: UniqueViolation } pg &&
            pg.ConstraintName == TeacherSeekResponseConfiguration.RequestTeacherUniqueIndex)
        {
            throw new InvalidOperationException(DomainErrorCodes.Relationships.TeacherSeekAlreadyAnswered, ex);
        }
    }
}
