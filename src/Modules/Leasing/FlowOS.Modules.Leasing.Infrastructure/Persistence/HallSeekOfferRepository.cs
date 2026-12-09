// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HallSeeks;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FlowOS.Modules.Leasing.Infrastructure.Persistence;

public sealed class HallSeekOfferRepository : IHallSeekOfferRepository
{
    // Named so the repository recognises ITS violation and no other: one live offer per (request, hall).
    internal const string LiveOfferUniqueIndex = "ux_hall_seek_offers_live_request_hall";

    private const string UniqueViolation = "23505";

    private readonly LeasingDbContext _db;

    public HallSeekOfferRepository(LeasingDbContext db) => _db = db;

    public Task<bool> HasBookedAsync(HallSeekRequestId requestId, Guid hallId, CancellationToken cancellationToken)
        => _db.HallSeekOffers.AsNoTracking().AnyAsync(o => o.RequestId == requestId && o.HallId == hallId && o.Status == HallSeekOfferStatus.Booked, cancellationToken);

    public Task<HallSeekOffer?> FindLiveAsync(TenantId host, HallSeekRequestId requestId, Guid hallId, CancellationToken cancellationToken)
        => _db.HallSeekOffers.FirstOrDefaultAsync(
            o => o.TenantId == host && o.RequestId == requestId && o.HallId == hallId && o.Status == HallSeekOfferStatus.Offered, cancellationToken);

    public async Task<IReadOnlyList<HallSeekOffer>> ListLiveAsync(
        TenantId host, IReadOnlyCollection<HallSeekRequestId> requestIds, CancellationToken cancellationToken)
        => requestIds.Count == 0
            ? []
            : await _db.HallSeekOffers
                .AsNoTracking()
                .Where(o => o.TenantId == host && o.Status == HallSeekOfferStatus.Offered && requestIds.Contains(o.RequestId))
                .OrderBy(o => o.OfferedAtUtc)
                .ThenBy(o => o.Id)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

    public async Task<IReadOnlyList<HallSeekOffer>> ListDeclinedAsync(
        TenantId host, IReadOnlyCollection<HallSeekRequestId> requestIds, CancellationToken cancellationToken)
        => requestIds.Count == 0
            ? []
            : await _db.HallSeekOffers
                .AsNoTracking()
                .Where(o => o.TenantId == host && o.Status == HallSeekOfferStatus.Declined && requestIds.Contains(o.RequestId))
                .OrderBy(o => o.OfferedAtUtc)
                .ThenBy(o => o.Id)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

    // «Elsewhere»: the request is Booked and this host holds no booked offer of it. A request that was withdrawn or expired is not Booked and says nothing.
    public async Task<IReadOnlyList<HallSeekOffer>> ListClosedElsewhereAsync(TenantId host, DateTimeOffset now, CancellationToken cancellationToken)
        => await _db.HallSeekOffers
            .AsNoTracking()
            .Where(o => o.TenantId == host && o.Status == HallSeekOfferStatus.Closed
                && _db.HallSeekRequests.Any(r => r.Id == o.RequestId && r.Status == HallSeekStatus.Booked && r.ExpiresAtUtc > now)
                && !_db.HallSeekOffers.Any(b => b.TenantId == host && b.RequestId == o.RequestId && b.Status == HallSeekOfferStatus.Booked))
            .OrderBy(o => o.OfferedAtUtc)
            .ThenBy(o => o.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<HallSeekOffer?> FindForTeacherAsync(PlatformActorId teacher, HallSeekOfferId id, CancellationToken cancellationToken)
        => _db.HallSeekOffers.FirstOrDefaultAsync(o => o.Id == id && o.TeacherActorId == teacher, cancellationToken);

    public async Task<IReadOnlyList<HallSeekOffer>> ListByIdsAsync(IReadOnlyCollection<HallSeekOfferId> ids, CancellationToken cancellationToken)
        => await _db.HallSeekOffers.AsNoTracking().Where(o => ids.Contains(o.Id)).OrderBy(o => o.OfferedAtUtc).ThenBy(o => o.Id).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<HallSeekOffer>> ListLiveForRequestAsync(HallSeekRequestId requestId, CancellationToken cancellationToken)
        => await _db.HallSeekOffers
            .Where(o => o.RequestId == requestId && o.Status == HallSeekOfferStatus.Offered)
            .OrderBy(o => o.OfferedAtUtc)
            .ThenBy(o => o.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task AddAsync(HallSeekOffer offer, CancellationToken cancellationToken)
        => await _db.HallSeekOffers.AddAsync(offer, cancellationToken).ConfigureAwait(false);

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException ex) when (
            ex.InnerException is PostgresException { SqlState: UniqueViolation } pg &&
            pg.ConstraintName == LiveOfferUniqueIndex)
        {
            throw new InvalidOperationException(DomainErrorCodes.HallSeekOffer.AlreadyOffered, ex);
        }
    }
}
