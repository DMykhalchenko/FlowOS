// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.HallSeeks;

namespace FlowOS.Modules.Leasing.Application.Queries;

// «Запропонувати зал» (D52-X63b, #12320). An offer belongs to the host, so every read names the tenant.
public interface IHallSeekOfferRepository
{
    // The host's live offer of this hall to this request, or null — the application half of «one live offer per (request, hall)»; the partial unique index is the other.
    Task<HallSeekOffer?> FindLiveAsync(TenantId host, HallSeekRequestId requestId, Guid hallId, CancellationToken cancellationToken);

    // The host's live offers to these requests, not tracked — what the host's list marks as «запропоновано».
    Task<IReadOnlyList<HallSeekOffer>> ListLiveAsync(TenantId host, IReadOnlyCollection<HallSeekRequestId> requestIds, CancellationToken cancellationToken);

    // The host's declined offers to these requests, not tracked — what the host's list answers with the quiet line «Викладач відхилив пропозицію» (D52-X63t).
    Task<IReadOnlyList<HallSeekOffer>> ListDeclinedAsync(TenantId host, IReadOnlyCollection<HallSeekRequestId> requestIds, CancellationToken cancellationToken);

    // This host's closed offers whose request the teacher fulfilled elsewhere, not tracked, while the request's own 30 days last — the quiet line «запит закрито, обрано інший зал» (D52-X63t).
    Task<IReadOnlyList<HallSeekOffer>> ListClosedElsewhereAsync(TenantId host, DateTimeOffset now, CancellationToken cancellationToken);

    // The teacher's own offer, tracked, whichever host made it — the one cross-tenant read, and why it takes the teacher: another person's id finds nothing.
    Task<HallSeekOffer?> FindForTeacherAsync(PlatformActorId teacher, HallSeekOfferId id, CancellationToken cancellationToken);

    // Every live offer to this request, tracked — what booking one closes.
    Task<IReadOnlyList<HallSeekOffer>> ListLiveForRequestAsync(HallSeekRequestId requestId, CancellationToken cancellationToken);

    // These offers, not tracked, whichever host made them — what the teacher's row in «Потребує дії» names (the hall, the days and the time). The item itself is addressed to the teacher, so no other person reaches an id.
    Task<IReadOnlyList<HallSeekOffer>> ListByIdsAsync(IReadOnlyCollection<HallSeekOfferId> ids, CancellationToken cancellationToken);

    // Whether the teacher's offer from this hall was the one booked — what says a refused rental of that hall answers this request.
    Task<bool> HasBookedAsync(HallSeekRequestId requestId, Guid hallId, CancellationToken cancellationToken);

    Task AddAsync(HallSeekOffer offer, CancellationToken cancellationToken);

    // Raises hall_seek_offer.already_offered when the unique index refuses the write (a lost race).
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
