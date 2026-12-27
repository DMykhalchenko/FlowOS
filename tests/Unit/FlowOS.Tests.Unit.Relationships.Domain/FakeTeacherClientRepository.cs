using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;

namespace FlowOS.Tests.Unit.Relationships.Domain;

internal sealed class FakeTeacherClientRepository : ITeacherClientRepository
{
    private readonly List<TeacherClientAct> _acts = [];
    private readonly List<TeacherClientProfile> _profiles = [];
    public int SaveChangesCallCount { get; private set; }

    public IReadOnlyList<TeacherClientAct> Acts => _acts.AsReadOnly();
    public IReadOnlyList<TeacherClientProfile> Profiles => _profiles.AsReadOnly();

    public Task<bool> ActExistsAsync(PlatformActorId teacherId, PlatformActorId clientActorId, Guid occurrenceRef, CancellationToken ct)
        => Task.FromResult(_acts.Any(a =>
            a.TeacherId == teacherId && a.ClientActorId == clientActorId && a.OccurrenceRef == occurrenceRef));

    public Task<IReadOnlyList<TeacherClientActRef>> ListActsByTeacherAsync(PlatformActorId teacherId, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<TeacherClientActRef>>([]);

    public Task<IReadOnlyList<Guid>> ListActOccurrencesAsync(PlatformActorId teacherId, PlatformActorId clientActorId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Guid>>([.. _acts.Where(a => a.TeacherId == teacherId && a.ClientActorId == clientActorId).Select(a => a.OccurrenceRef)]);

    public Task<bool> AnyActAsync(PlatformActorId teacherId, PlatformActorId clientActorId, CancellationToken ct)
        => Task.FromResult(_acts.Any(a => a.TeacherId == teacherId && a.ClientActorId == clientActorId));

    public Task<(int Count, DateTimeOffset? LastAt)> GetActSummaryAsync(PlatformActorId teacherId, PlatformActorId clientActorId, CancellationToken ct)
    {
        var mine = _acts.Where(a => a.TeacherId == teacherId && a.ClientActorId == clientActorId).ToList();
        return Task.FromResult((mine.Count, mine.Count == 0 ? (DateTimeOffset?)null : mine.Max(a => a.OccurredAtUtc)));
    }

    public Task AddActAsync(TeacherClientAct act, CancellationToken ct)
    {
        _acts.Add(act);
        return Task.CompletedTask;
    }

    public Task<TeacherClientProfile?> FindProfileAsync(PlatformActorId teacherId, PlatformActorId clientActorId, CancellationToken ct)
        => Task.FromResult(_profiles.FirstOrDefault(p => p.TeacherId == teacherId && p.ClientActorId == clientActorId));

    public Task<IReadOnlyList<TeacherClientProfile>> FindProfilesByClientActorAsync(PlatformActorId clientActorId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<TeacherClientProfile>>(_profiles.Where(p => p.ClientActorId == clientActorId).ToList());

    public Task AddProfileAsync(TeacherClientProfile profile, CancellationToken ct)
    {
        _profiles.Add(profile);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<ClientRelationshipSummary>> GetClientRelationshipsForTeacherAsync(
        PlatformActorId teacherId, CancellationToken ct)
    {
        var byClient = _acts.Where(a => a.TeacherId == teacherId).GroupBy(a => a.ClientActorId);
        var result = byClient.Select(g =>
        {
            var profile = _profiles.FirstOrDefault(p => p.TeacherId == teacherId && p.ClientActorId == g.Key);
            return new ClientRelationshipSummary(
                g.Key,
                profile?.DisplayLabel,
                profile?.Hidden ?? false,
                g.Min(a => a.OccurredAtUtc),
                g.Max(a => a.OccurredAtUtc),
                g.Count());
        }).ToList();

        return Task.FromResult<IReadOnlyList<ClientRelationshipSummary>>(result);
    }

    public Task SaveChangesAsync(CancellationToken ct)
    {
        SaveChangesCallCount++;
        return Task.CompletedTask;
    }
}
