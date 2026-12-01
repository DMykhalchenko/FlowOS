using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Tests.Unit.Relationships.Domain;

internal sealed class FakeStudentProfileRepository : IStudentProfileRepository
{
    private readonly Dictionary<StudentProfileId, StudentProfile> _store = [];
    public bool SaveChangesCalled { get; private set; }

    public Task<StudentProfile?> FindAsync(StudentProfileId id, CancellationToken ct)
    {
        _store.TryGetValue(id, out var profile);
        return Task.FromResult(profile);
    }

    public Task<StudentProfile?> FindByActorAsync(PlatformActorId actorId, CancellationToken ct)
    {
        var profile = _store.Values.FirstOrDefault(p => p.ActorId == actorId);
        return Task.FromResult(profile);
    }

    // The real query narrows by the eligibility; the aggregate decides again, so the fake only has to leave out what was already offered.
    public Task<IReadOnlyList<StudentProfile>> GetContactOfferCandidatesAsync(int batchSize, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<StudentProfile>>([.. _store.Values.Where(p => p.ContactOffer is null).Take(batchSize)]);

    public Task<IReadOnlyList<StudentProfile>> GetContactOffersDueAsync(DateTimeOffset now, int batchSize, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<StudentProfile>>([.. _store.Values.Where(p => p.IsContactOfferDue(now)).Take(batchSize)]);

    public Task AddAsync(StudentProfile profile, CancellationToken ct)
    {
        _store[profile.Id] = profile;
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken ct)
    {
        SaveChangesCalled = true;
        return Task.CompletedTask;
    }
}
