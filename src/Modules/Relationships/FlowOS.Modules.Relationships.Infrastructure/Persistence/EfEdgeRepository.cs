using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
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
            .Select(e => new { e.StudentId.Value, e.EstablishedAt })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return rows.Select(r => new RecentStudentEdge(new PlatformActorId(r.Value), r.EstablishedAt)).ToList().AsReadOnly();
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

    public Task<StudentStudioEdge?> FindStudentStudioEdgeAsync(PlatformActorId student, TenantId studio, CancellationToken cancellationToken)
        => _db.StudentStudioEdges.FirstOrDefaultAsync(e => e.StudentId == student && e.StudioId == studio, cancellationToken);

    public async Task<IReadOnlyList<TenantId>> GetStudiosForStudentAsync(PlatformActorId studentId, CancellationToken cancellationToken)
    {
        var ids = await _db.StudentStudioEdges
            .Where(e => e.StudentId == studentId)
            .Select(e => e.StudioId.Value)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return [.. ids.Select(id => new TenantId(id))];
    }

    public Task AddStudentStudioEdgeAsync(StudentStudioEdge edge, CancellationToken cancellationToken)
    {
        _db.StudentStudioEdges.Add(edge);
        return Task.CompletedTask;
    }

    public Task RemoveStudentStudioEdgeAsync(StudentStudioEdge edge, CancellationToken cancellationToken)
    {
        _db.StudentStudioEdges.Remove(edge);
        return Task.CompletedTask;
    }

    public Task<FollowEdge?> FindFollowAsync(PlatformActorId follower, PlatformActorId followed, CancellationToken cancellationToken)
        => _db.FollowEdges.FirstOrDefaultAsync(e => e.FollowerId == follower && e.FollowedId == followed, cancellationToken);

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
        var ids = await _db.FollowEdges
            .Where(e => e.FollowerId == followerId)
            .Where(e => !_db.FollowBlocks.Any(b => b.BlockedId == followerId && b.BlockerId == e.FollowedId))
            .Select(e => e.FollowedId.Value)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return ids.Select(id => new PlatformActorId(id)).ToList().AsReadOnly();
    }

    public Task<bool> IsFollowingAsync(PlatformActorId follower, PlatformActorId followed, CancellationToken cancellationToken)
        => _db.FollowEdges.AnyAsync(e => e.FollowerId == follower && e.FollowedId == followed, cancellationToken);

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
