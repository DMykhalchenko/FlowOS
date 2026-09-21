// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Platform.Infrastructure.Audit;

// Resolves the same scoped PlatformDbContext as every other Platform repository, on purpose: a change
// handler stages its entry through Add and the aggregate repository's SaveChangesAsync commits both in ONE
// transaction (ADR-0022 §1 — "written in the same transaction as the change it records").
internal sealed class OperatorAuditRepository : IOperatorAuditRepository
{
    private readonly PlatformDbContext _db;

    public OperatorAuditRepository(PlatformDbContext db) => _db = db;

    public void Add(OperatorAuditEntry entry) => _db.Set<OperatorAuditEntry>().Add(entry);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => _db.SaveChangesAsync(cancellationToken);

    public Task<bool> ExistsForSourceEventAsync(Guid sourceEventId, CancellationToken cancellationToken)
        => _db.Set<OperatorAuditEntry>().AnyAsync(e => e.SourceEventId == sourceEventId, cancellationToken);

    public async Task<IReadOnlyList<OperatorAuditEntry>> ListAsync(
        OperatorAuditFilter filter, int skip, int take, CancellationToken cancellationToken)
    {
        var query = _db.Set<OperatorAuditEntry>().AsNoTracking().AsQueryable();

        if (filter.Actor is { } actor)
            query = query.Where(e => e.ActorId == actor);
        if (!string.IsNullOrWhiteSpace(filter.Action))
            query = query.Where(e => e.Action == filter.Action);
        if (filter.SubjectKind is { } kind)
            query = query.Where(e => e.SubjectKind == kind);
        if (filter.SubjectId is { } subjectId)
            query = query.Where(e => e.SubjectId == subjectId);
        if (filter.StudioId is { } studioId)
            query = query.Where(e => e.SubjectStudioId == studioId);
        if (filter.FromUtc is { } from)
            query = query.Where(e => e.OccurredAtUtc >= from);
        if (filter.ToUtc is { } to)
            query = query.Where(e => e.OccurredAtUtc < to);

        // Id as the tiebreak: two entries in one instant must not swap places between page requests.
        return await query
            .OrderByDescending(e => e.OccurredAtUtc).ThenByDescending(e => e.Id)
            .Skip(skip).Take(take)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken)
        => _db.Set<OperatorAuditEntry>()
            .Where(e => e.OccurredAtUtc < cutoff)
            .ExecuteDeleteAsync(cancellationToken);
}
