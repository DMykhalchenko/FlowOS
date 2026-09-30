using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;

namespace FlowOS.Tests.Unit.Practitioner.Application;

internal sealed class FakePractitionerProfileRepository : IPractitionerProfileRepository
{
    private readonly Dictionary<PractitionerProfileId, PractitionerProfile> _store = [];
    public bool SaveChangesCalled { get; private set; }
    // #5129 — lets a test distinguish "rejected the shape BEFORE the lookup" from "the lookup threw".
    public int FindBySlugCalls { get; private set; }

    public Task<PractitionerProfile?> FindAsync(PractitionerProfileId id, CancellationToken cancellationToken)
    {
        _store.TryGetValue(id, out var profile);
        return Task.FromResult(profile);
    }

    public Task<PractitionerProfile?> FindByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var profile = _store.Values.FirstOrDefault(p => p.ActorId == actorId);
        return Task.FromResult(profile);
    }

    public Task<IReadOnlyList<PublicPractitionerRef>> ListPublicProfilesAsync(CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<PublicPractitionerRef>>(
            _store.Values
                .Where(p => p.Status == PractitionerStatus.Active)
                .Select(p => new PublicPractitionerRef(p.ActorId, p.Slug.Value))
                .ToList());

    public Task<IReadOnlyList<PractitionerProfile>> GetByDisciplineAsync(
        string disciplineName, int skip, int take, CancellationToken cancellationToken)
    {
        IReadOnlyList<PractitionerProfile> results = _store.Values
            .Where(p => p.Disciplines.Any(d => string.Equals(d.Name, disciplineName, StringComparison.OrdinalIgnoreCase)))
            .Skip(skip).Take(take).ToList();
        return Task.FromResult(results);
    }

    public Task<IReadOnlyList<PractitionerProfile>> GetByActorIdsAsync(
        IReadOnlyList<PlatformActorId> actorIds, CancellationToken cancellationToken)
    {
        var wanted = actorIds.Select(a => a.Value).ToHashSet();
        IReadOnlyList<PractitionerProfile> results = _store.Values
            .Where(p => wanted.Contains(p.ActorId.Value) && p.Status == PractitionerStatus.Active)
            .ToList();
        return Task.FromResult(results);
    }

    public Task<IReadOnlyList<PractitionerProfile>> SearchAsync(
        IReadOnlyList<string>? disciplineNames,
        string? elementCluster,
        int skip,
        int take,
        CancellationToken cancellationToken,
        IReadOnlyList<PractitionerProfileId>? profileIdAllowList = null,
        string? nameContains = null)
    {
        if (profileIdAllowList is { Count: 0 })
            return Task.FromResult<IReadOnlyList<PractitionerProfile>>([]);

        var query = _store.Values.Where(p => p.Status == PractitionerStatus.Active);
        if (profileIdAllowList is { Count: > 0 })
            query = query.Where(p => profileIdAllowList.Contains(p.Id));
        if (disciplineNames is { Count: > 0 })
            query = query.Where(p => p.Disciplines.Any(d => disciplineNames.Contains(d.Name)));
        if (!string.IsNullOrWhiteSpace(nameContains))
            query = query.Where(p => p.DisplayName.Contains(nameContains.Trim(), StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(elementCluster)
            && Enum.TryParse<DisciplineElement>(elementCluster, ignoreCase: true, out var element))
        {
            query = query.Where(p => p.Disciplines.Any(d => d.Element == element));
        }
        IReadOnlyList<PractitionerProfile> results = query.Skip(skip).Take(take).ToList();
        return Task.FromResult(results);
    }

    public Task AddAsync(PractitionerProfile profile, CancellationToken cancellationToken)
    {
        _store[profile.Id] = profile;
        return Task.CompletedTask;
    }

    public Task<PractitionerProfile?> FindBySlugAsync(PractitionerSlug slug, CancellationToken cancellationToken)
    {
        // The parse that used to live here — mirroring an EF predicate that called PractitionerSlug.From
        // inside itself — is gone with the thing it mirrored (#5229). A malformed value can no longer
        // reach this method in production either, so a double that threw here would now be doubling
        // behaviour that does not exist. The parse, and the decision about what a malformed handle
        // MEANS, belong to the caller and are tested there.
        FindBySlugCalls++;
        var profile = _store.Values.FirstOrDefault(p => p.Slug.Value == slug.Value);
        return Task.FromResult(profile);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveChangesCalled = true;
        return Task.CompletedTask;
    }
}
