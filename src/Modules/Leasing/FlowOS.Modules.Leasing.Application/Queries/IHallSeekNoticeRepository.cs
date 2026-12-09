// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Leasing.Domain.HallSeeks;

namespace FlowOS.Modules.Leasing.Application.Queries;

// «Шукаю зал», the notice (D52-X63u, #12320 layer 9): the teacher is told once per request.
public interface IHallSeekNoticeRepository
{
    // The ids among these that already have a notice, not tracked.
    Task<IReadOnlySet<Guid>> ListNoticedAsync(IReadOnlyCollection<HallSeekRequestId> requestIds, CancellationToken cancellationToken);

    // The notices of one request (at most one, the unique index), not tracked: the teacher's «Потребує дії» row is about the notice, and it ends with the request.
    Task<IReadOnlyList<HallSeekNotice>> ListForRequestAsync(HallSeekRequestId requestId, CancellationToken cancellationToken);

    Task<IReadOnlyList<HallSeekNotice>> ListByIdsAsync(IReadOnlyCollection<HallSeekNoticeId> ids, CancellationToken cancellationToken);

    Task AddAsync(HallSeekNotice notice, CancellationToken cancellationToken);

    // False when the unique index on the request refuses the write: another handler told the teacher first, which is the answer and not a failure.
    Task<bool> TrySaveAsync(CancellationToken cancellationToken);
}
