// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence;

public sealed class EfSeekMatchNoticeRepository(RelationshipsDbContext db) : ISeekMatchNoticeRepository
{
    public async Task<IReadOnlyList<SeekMatchNotice>> GetOfStudentAsync(PlatformActorId student, CancellationToken cancellationToken) =>
        await db.SeekMatchNotices
            .Where(n => n.StudentId == student)
            .OrderByDescending(n => n.NotifiedAtUtc)
            .ThenBy(n => n.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<SessionInterestRequest>> GetOpenSeekRequestsAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken) =>
        await db.SessionInterestRequests
            .AsNoTracking()
            .Where(r => r.Status == RequestStatus.Open && r.Window == null && r.ExpiresAtUtc > nowUtc)
            .OrderBy(r => r.RequestedAtUtc)
            .ThenBy(r => r.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task AddAsync(SeekMatchNotice notice, CancellationToken cancellationToken) =>
        await db.SeekMatchNotices.AddAsync(notice, cancellationToken).ConfigureAwait(false);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
