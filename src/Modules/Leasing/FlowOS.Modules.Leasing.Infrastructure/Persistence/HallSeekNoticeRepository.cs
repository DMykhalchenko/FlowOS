// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HallSeeks;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FlowOS.Modules.Leasing.Infrastructure.Persistence;

public sealed class HallSeekNoticeRepository : IHallSeekNoticeRepository
{
    // Named so the repository recognises ITS violation and no other: one notice per request.
    internal const string RequestUniqueIndex = "ux_hall_seek_notices_request";

    private const string UniqueViolation = "23505";

    private readonly LeasingDbContext _db;

    public HallSeekNoticeRepository(LeasingDbContext db) => _db = db;

    public async Task<IReadOnlySet<Guid>> ListNoticedAsync(IReadOnlyCollection<HallSeekRequestId> requestIds, CancellationToken cancellationToken)
        => requestIds.Count == 0
            ? new HashSet<Guid>()
            : (await _db.HallSeekNotices.AsNoTracking().Where(n => requestIds.Contains(n.RequestId)).OrderBy(n => n.RequestId).Select(n => n.RequestId).ToListAsync(cancellationToken).ConfigureAwait(false))
                .Select(id => id.Value).ToHashSet();

    public async Task<IReadOnlyList<HallSeekNotice>> ListForRequestAsync(HallSeekRequestId requestId, CancellationToken cancellationToken)
        => await _db.HallSeekNotices.AsNoTracking().Where(n => n.RequestId == requestId).OrderBy(n => n.NotifiedAtUtc).ThenBy(n => n.Id).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<HallSeekNotice>> ListByIdsAsync(IReadOnlyCollection<HallSeekNoticeId> ids, CancellationToken cancellationToken)
        => ids.Count == 0
            ? []
            : await _db.HallSeekNotices.AsNoTracking().Where(n => ids.Contains(n.Id)).OrderBy(n => n.NotifiedAtUtc).ThenBy(n => n.Id).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task AddAsync(HallSeekNotice notice, CancellationToken cancellationToken)
        => await _db.HallSeekNotices.AddAsync(notice, cancellationToken).ConfigureAwait(false);

    public async Task<bool> TrySaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: UniqueViolation } pg && pg.ConstraintName == RequestUniqueIndex)
        {
            // The lost insert stays tracked, and the match service tells several teachers on this scope: left in place it would be
            // retried (and refused) by every later save, so nobody after it would be told. Drop the notice and its outbox rows.
            foreach (var added in _db.ChangeTracker.Entries().Where(e => e.State == EntityState.Added).ToList())
                added.State = EntityState.Detached;

            return false;
        }
    }
}
