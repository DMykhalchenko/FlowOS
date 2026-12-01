// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence;

public sealed class EfEdgeRepository : IEdgeRepository
{
    private readonly RelationshipsDbContext _db;

    public EfEdgeRepository(RelationshipsDbContext db) => _db = db;

    public Task<TeacherStudentEdge?> FindTeacherEdgeAsync(PlatformActorId teacher, PlatformActorId student, CancellationToken cancellationToken)
        => _db.TeacherStudentEdges.FirstOrDefaultAsync(e => e.TeacherId == teacher && e.StudentId == student, cancellationToken);

    public async Task<IReadOnlyList<PlatformActorId>> GetStudentsForTeacherAsync(PlatformActorId teacherId, CancellationToken cancellationToken)
    {
        var ids = await _db.TeacherStudentEdges
            .Where(e => e.TeacherId == teacherId)
            .Select(e => e.StudentId.Value)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return ids.Select(id => new PlatformActorId(id)).ToList().AsReadOnly();
    }

    public async Task<IReadOnlyList<RecentStudentEdge>> GetRecentStudentsForTeacherAsync(PlatformActorId teacherId, int take, CancellationToken cancellationToken)
    {
        var rows = await _db.TeacherStudentEdges
            .Where(e => e.TeacherId == teacherId)
            .OrderByDescending(e => e.EstablishedAt)
            .Take(take)
            .Select(e => new { e.StudentId.Value, e.EstablishedAt, e.IsChannelOpen })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return rows.Select(r => new RecentStudentEdge(new PlatformActorId(r.Value), r.EstablishedAt, r.IsChannelOpen)).ToList().AsReadOnly();
    }

    public async Task<IReadOnlyList<PlatformActorId>> GetTeachersWithOpenChannelForStudentAsync(PlatformActorId studentId, CancellationToken cancellationToken)
    {
        var ids = await _db.TeacherStudentEdges
            .Where(e => e.StudentId == studentId && e.IsChannelOpen)
            .Select(e => e.TeacherId.Value)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return ids.Select(id => new PlatformActorId(id)).ToList().AsReadOnly();
    }

    public Task AddTeacherEdgeAsync(TeacherStudentEdge edge, CancellationToken cancellationToken)
    {
        _db.TeacherStudentEdges.Add(edge);
        return Task.CompletedTask;
    }

    public Task RemoveTeacherEdgeAsync(TeacherStudentEdge edge, CancellationToken cancellationToken)
    {
        _db.TeacherStudentEdges.Remove(edge);
        return Task.CompletedTask;
    }


    public Task<FollowEdge?> FindFollowAsync(PlatformActorId follower, FollowedRef followed, CancellationToken cancellationToken)
        => _db.FollowEdges.FirstOrDefaultAsync(
            e => e.FollowerId == follower && e.FollowedKind == followed.Kind && e.FollowedId == followed.Id,
            cancellationToken);

    // #2643 — THE BLOCK IS SUBTRACTED HERE, once, in the only place that can answer the question.
    //
    // This used to return the raw follow set and leave every caller to remember to subtract the blockers.
    // Three callers, one remembered. So a person a practitioner had BLOCKED still saw that practitioner's
    // classes in «Актуальне» and «Улюблені» — the safety valve was fitted and the pipe went round it.
    //
    // A rule that must be re-applied by hand at every projection is not a rule, it is a reminder. The fix is
    // not to add the filter twice more; it is to make the unfiltered answer UNAVAILABLE.
    public async Task<IReadOnlyList<PlatformActorId>> GetFollowedActorsAsync(PlatformActorId followerId, CancellationToken cancellationToken)
    {
        // Two statements, not one anti-join, and deliberately so (#2650): FollowedId is now a raw Guid (the
        // followed party may be a studio), while FollowBlock.BlockerId is a PlatformActorId with a value
        // conversion. EF cannot translate a comparison across those, and the correlated subquery it used to
        // produce silently became client-evaluation-or-throw. A translatable `Contains` says the same thing.
        //
        // The rule still lives HERE, in the one place that can answer the question (#2643) — that is what
        // matters. A blocked follower must not receive the blocker's Intents, and no caller is trusted to
        // remember it.
        var blockers = await _db.FollowBlocks
            .Where(b => b.BlockedId == followerId)
            .Select(b => b.BlockerId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var blockerIds = blockers.Select(b => b.Value).ToList();

        var ids = await _db.FollowEdges
            .Where(e => e.FollowerId == followerId && e.FollowedKind == FollowedKind.Actor)
            .Where(e => !blockerIds.Contains(e.FollowedId))
            .OrderBy(e => e.FollowedId) // #11449 — the row order of «Обране» follows this; the edge keeps no creation time to read instead
            .Select(e => e.FollowedId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return ids.Select(id => new PlatformActorId(id)).ToList().AsReadOnly();
    }

    // #2650 — the studio leg, from the SAME table. It used to live in student_studio_edges, a second aggregate
    // with its own events, config and repository methods, differing from FollowEdge in one thing: what it
    // pointed at. That divergence is what let #2643 happen — the block filter was added to one copy and not
    // the other. One table, one place to forget a rule.
    //
    // No block filter here, and that is the MODEL, not an omission: a studio has no will. It cannot block.
    // Only a person can (ADR-0016). A practitioner who wants someone to stop seeing their classes blocks as
    // themselves, and the actor query above already carries it.
    public async Task<IReadOnlyList<TenantId>> GetFollowedStudiosAsync(PlatformActorId followerId, CancellationToken cancellationToken)
    {
        var ids = await _db.FollowEdges
            .Where(e => e.FollowerId == followerId && e.FollowedKind == FollowedKind.Studio)
            .OrderBy(e => e.FollowedId) // #11449
            .Select(e => e.FollowedId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return ids.Select(id => new TenantId(id)).ToList().AsReadOnly();
    }

    // Reverse of GetFollowedActorsAsync (#4907) — deliberately unfiltered by block, unlike the forward
    // query: the block-management surface needs to list an already-blocked follower so it can be
    // unblocked, not hide the very row the surface exists to show.
    public async Task<IReadOnlyList<PlatformActorId>> GetFollowersAsync(PlatformActorId followedId, CancellationToken cancellationToken)
    {
        var ids = await _db.FollowEdges
            .Where(e => e.FollowedKind == FollowedKind.Actor && e.FollowedId == followedId.Value)
            .Select(e => e.FollowerId.Value)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return ids.Select(id => new PlatformActorId(id)).ToList().AsReadOnly();
    }

    public Task<int> CountStudioFollowersAsync(TenantId studio, CancellationToken cancellationToken)
        => _db.FollowEdges.CountAsync(
            e => e.FollowedKind == FollowedKind.Studio && e.FollowedId == studio.Value,
            cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, int>> CountActorFollowersAsync(IReadOnlyCollection<PlatformActorId> actors, CancellationToken cancellationToken)
    {
        if (actors.Count == 0)
            return new Dictionary<Guid, int>();

        var ids = actors.Select(a => a.Value).Distinct().ToList();
        return await _db.FollowEdges
            .Where(e => e.FollowedKind == FollowedKind.Actor && ids.Contains(e.FollowedId))
            .GroupBy(e => e.FollowedId)
            .Select(g => new { Id = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Id, x => x.Count, cancellationToken)
            .ConfigureAwait(false);
    }

    public Task<bool> IsFollowingAsync(PlatformActorId follower, FollowedRef followed, CancellationToken cancellationToken)
        => _db.FollowEdges.AnyAsync(
            e => e.FollowerId == follower && e.FollowedKind == followed.Kind && e.FollowedId == followed.Id,
            cancellationToken);

    public Task AddFollowAsync(FollowEdge edge, CancellationToken cancellationToken)
    {
        _db.FollowEdges.Add(edge);
        return Task.CompletedTask;
    }

    public Task RemoveFollowAsync(FollowEdge edge, CancellationToken cancellationToken)
    {
        _db.FollowEdges.Remove(edge);
        return Task.CompletedTask;
    }

    public Task<FollowBlock?> FindFollowBlockAsync(PlatformActorId blocker, PlatformActorId blocked, CancellationToken cancellationToken)
        => _db.FollowBlocks.FirstOrDefaultAsync(e => e.BlockerId == blocker && e.BlockedId == blocked, cancellationToken);

    public async Task<IReadOnlyList<PlatformActorId>> GetActorsBlockingAsync(PlatformActorId blockedId, CancellationToken cancellationToken)
    {
        var ids = await _db.FollowBlocks
            .Where(e => e.BlockedId == blockedId)
            .Select(e => e.BlockerId.Value)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return ids.Select(id => new PlatformActorId(id)).ToList().AsReadOnly();
    }

    public async Task<IReadOnlyList<PlatformActorId>> GetBlockedByActorAsync(PlatformActorId blockerId, CancellationToken cancellationToken)
    {
        var ids = await _db.FollowBlocks
            .Where(e => e.BlockerId == blockerId)
            .Select(e => e.BlockedId.Value)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return ids.Select(id => new PlatformActorId(id)).ToList().AsReadOnly();
    }

    public Task AddFollowBlockAsync(FollowBlock block, CancellationToken cancellationToken)
    {
        _db.FollowBlocks.Add(block);
        return Task.CompletedTask;
    }

    public Task RemoveFollowBlockAsync(FollowBlock block, CancellationToken cancellationToken)
    {
        _db.FollowBlocks.Remove(block);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
