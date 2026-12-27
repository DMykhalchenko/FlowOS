// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence;

public sealed class EfTeacherClientRepository : ITeacherClientRepository
{
    private readonly RelationshipsDbContext _db;

    public EfTeacherClientRepository(RelationshipsDbContext db) => _db = db;

    public Task<bool> ActExistsAsync(
        PlatformActorId teacherId, PlatformActorId clientActorId, Guid occurrenceRef, CancellationToken cancellationToken)
        => _db.TeacherClientActs.AnyAsync(
            a => a.TeacherId == teacherId && a.ClientActorId == clientActorId && a.OccurrenceRef == occurrenceRef,
            cancellationToken);

    public async Task<IReadOnlyList<Guid>> ListActOccurrencesAsync(PlatformActorId teacherId, PlatformActorId clientActorId, CancellationToken cancellationToken) =>
        await _db.TeacherClientActs
            .AsNoTracking()
            .Where(a => a.TeacherId == teacherId && a.ClientActorId == clientActorId)
            .OrderByDescending(a => a.OccurredAtUtc)
            .Select(a => a.OccurrenceRef)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<TeacherClientActRef>> ListActsByTeacherAsync(PlatformActorId teacherId, CancellationToken cancellationToken) =>
        await _db.TeacherClientActs
            .AsNoTracking()
            .Where(a => a.TeacherId == teacherId)
            .OrderBy(a => a.OccurredAtUtc)
            .Select(a => new TeacherClientActRef(a.ClientActorId, a.OccurrenceRef, a.OccurredAtUtc))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<bool> AnyActAsync(PlatformActorId teacherId, PlatformActorId clientActorId, CancellationToken cancellationToken)
        => _db.TeacherClientActs.AnyAsync(a => a.TeacherId == teacherId && a.ClientActorId == clientActorId, cancellationToken);

    public async Task<(int Count, DateTimeOffset? LastAt)> GetActSummaryAsync(PlatformActorId teacherId, PlatformActorId clientActorId, CancellationToken cancellationToken)
    {
        var acts = _db.TeacherClientActs.Where(a => a.TeacherId == teacherId && a.ClientActorId == clientActorId);
        var count = await acts.CountAsync(cancellationToken).ConfigureAwait(false);
        if (count == 0)
            return (0, null);

        var last = await acts.MaxAsync(a => a.OccurredAtUtc, cancellationToken).ConfigureAwait(false);
        return (count, last);
    }

    public Task AddActAsync(TeacherClientAct act, CancellationToken cancellationToken)
    {
        _db.TeacherClientActs.Add(act);
        return Task.CompletedTask;
    }

    public Task<TeacherClientProfile?> FindProfileAsync(
        PlatformActorId teacherId, PlatformActorId clientActorId, CancellationToken cancellationToken)
        => _db.TeacherClientProfiles.FirstOrDefaultAsync(
            p => p.TeacherId == teacherId && p.ClientActorId == clientActorId, cancellationToken);

    public async Task<IReadOnlyList<TeacherClientProfile>> FindProfilesByClientActorAsync(
        PlatformActorId clientActorId, CancellationToken cancellationToken)
        => await _db.TeacherClientProfiles.Where(p => p.ClientActorId == clientActorId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task AddProfileAsync(TeacherClientProfile profile, CancellationToken cancellationToken)
    {
        _db.TeacherClientProfiles.Add(profile);
        return Task.CompletedTask;
    }

    public async Task<IReadOnlyList<ClientRelationshipSummary>> GetClientRelationshipsForTeacherAsync(
        PlatformActorId teacherId, CancellationToken cancellationToken)
    {
        // INV-REL-003 — the query joins only on TeacherId; no path here accepts a bare TenantId.
        var acts = await _db.TeacherClientActs
            .Where(a => a.TeacherId == teacherId)
            .GroupBy(a => a.ClientActorId)
            .Select(g => new
            {
                ClientActorId = g.Key,
                RelationshipStartedAt = g.Min(a => a.OccurredAtUtc),
                LastActAt = g.Max(a => a.OccurredAtUtc),
                ActCount = g.Count()
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        if (acts.Count == 0)
            return [];

        var clientIds = acts.Select(a => a.ClientActorId).ToList();
        var lastOccurrences = (await _db.TeacherClientActs
                .Where(a => a.TeacherId == teacherId)
                .OrderByDescending(a => a.OccurredAtUtc)
                .Select(a => new { a.ClientActorId, a.OccurrenceRef })
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false))
            .GroupBy(a => a.ClientActorId)
            .ToDictionary(g => g.Key, g => g.First().OccurrenceRef);
        var profiles = await _db.TeacherClientProfiles
            .Where(p => p.TeacherId == teacherId && clientIds.Contains(p.ClientActorId))
            .ToDictionaryAsync(p => p.ClientActorId, cancellationToken)
            .ConfigureAwait(false);

        return acts
            .Select(a =>
            {
                profiles.TryGetValue(a.ClientActorId, out var profile);
                return new ClientRelationshipSummary(
                    a.ClientActorId,
                    profile?.DisplayLabel,
                    profile?.Hidden ?? false,
                    a.RelationshipStartedAt,
                    a.LastActAt,
                    a.ActCount,
                    lastOccurrences.GetValueOrDefault(a.ClientActorId));
            })
            .ToList()
            .AsReadOnly();
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
