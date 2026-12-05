// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Aggregates;

namespace FlowOS.Modules.Relationships.Application.Queries;

// #12147 layer 15 — reads are scoped to one student, but for the sweep's.
public interface ISeekMatchNoticeRepository
{
    // Every notice the student was ever sent, newest first: at most one a week, so a small read.
    Task<IReadOnlyList<SeekMatchNotice>> GetOfStudentAsync(PlatformActorId student, CancellationToken cancellationToken);

    // The one read across students, for the sweep: every Open «Шукаю» request (no date) still alive.
    Task<IReadOnlyList<SessionInterestRequest>> GetOpenSeekRequestsAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken);

    Task AddAsync(SeekMatchNotice notice, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
