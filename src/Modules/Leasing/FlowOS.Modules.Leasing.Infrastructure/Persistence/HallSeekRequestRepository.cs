// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HallSeeks;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FlowOS.Modules.Leasing.Infrastructure.Persistence;

public sealed class HallSeekRequestRepository : IHallSeekRepository
{
    // Named so the repository recognises ITS violation and no other: one Open request per teacher.
    internal const string OpenTeacherUniqueIndex = "ux_hall_seek_requests_open_teacher";

    private const string UniqueViolation = "23505";

    private readonly LeasingDbContext _db;

    public HallSeekRequestRepository(LeasingDbContext db) => _db = db;

    public Task<HallSeekRequest?> FindAsync(PlatformActorId teacher, HallSeekRequestId id, CancellationToken cancellationToken)
        => _db.HallSeekRequests.FirstOrDefaultAsync(r => r.TeacherActorId == teacher && r.Id == id, cancellationToken);

    public Task<HallSeekRequest?> FindByIdAsync(HallSeekRequestId id, CancellationToken cancellationToken)
        => _db.HallSeekRequests.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public Task<HallSeekRequest?> FindOpenAsync(PlatformActorId teacher, CancellationToken cancellationToken)
        => _db.HallSeekRequests.FirstOrDefaultAsync(r => r.TeacherActorId == teacher && r.Status == HallSeekStatus.Open, cancellationToken);

    public Task<HallSeekRequest?> FindLatestAsync(PlatformActorId teacher, CancellationToken cancellationToken)
        => _db.HallSeekRequests.AsNoTracking().Where(r => r.TeacherActorId == teacher)
            .OrderByDescending(r => r.PublishedAtUtc).FirstOrDefaultAsync(cancellationToken);

    public Task<bool> HasRequestSinceAsync(PlatformActorId teacher, DateTimeOffset since, CancellationToken cancellationToken)
        => _db.HallSeekRequests.AnyAsync(r => r.TeacherActorId == teacher && (r.Status == HallSeekStatus.Open || r.PublishedAtUtc >= since), cancellationToken);

    public async Task AddAsync(HallSeekRequest request, CancellationToken cancellationToken)
        => await _db.HallSeekRequests.AddAsync(request, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<HallSeekRequest>> GetOpenDueAsync(DateTimeOffset now, int batchSize, CancellationToken cancellationToken)
        => await _db.HallSeekRequests
            .Where(r => r.Status == HallSeekStatus.Open && r.ExpiresAtUtc <= now)
            .OrderBy(r => r.ExpiresAtUtc)
            .Take(batchSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<(HallSeekRequest Request, DateTimeOffset WindowEndUtc)>> GetOpenWindowPassedAsync(DateTimeOffset now, int batchSize, CancellationToken cancellationToken)
    {
        var rows = await (
                from r in _db.HallSeekRequests
                join n in _db.HallSeekNotices on r.Id equals n.RequestId
                where r.Status == HallSeekStatus.Open && n.WindowEndUtc != null && n.WindowEndUtc <= now
                orderby n.WindowEndUtc
                select new { Request = r, WindowEnd = n.WindowEndUtc!.Value })
            .Take(batchSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return rows.Select(x => (x.Request, x.WindowEnd)).ToList();
    }

    public Task<HallSeekRequest?> FindLatestTrackedAsync(PlatformActorId teacher, CancellationToken cancellationToken)
        => _db.HallSeekRequests.Where(r => r.TeacherActorId == teacher).OrderByDescending(r => r.PublishedAtUtc).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<HallSeekRequest>> ListOpenInCitiesAsync(
        IReadOnlyCollection<string> citySlugs, DateTimeOffset now, int take, CancellationToken cancellationToken)
        => citySlugs.Count == 0
            ? []
            : await _db.HallSeekRequests
                .AsNoTracking()
                .Where(r => r.Status == HallSeekStatus.Open && r.ExpiresAtUtc > now && citySlugs.Contains(r.CitySlug))
                .OrderByDescending(r => r.PublishedAtUtc)
                .ThenBy(r => r.Id)
                .Take(take)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

    public async Task<bool> TrySaveConcurrentlyAsync(HallSeekRequest request, CancellationToken cancellationToken)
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

    // The handlers' check is check-then-act, so the loser of a race reaches the index. Translate THAT index's refusal — matched by name,
    // never by the bare SQLSTATE — into the same error the check raises.
    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException ex) when (
            ex.InnerException is PostgresException { SqlState: UniqueViolation } pg &&
            pg.ConstraintName == OpenTeacherUniqueIndex)
        {
            throw new InvalidOperationException(DomainErrorCodes.HallSeek.AlreadyOpen, ex);
        }
    }
}
