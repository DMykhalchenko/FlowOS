using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence;

internal sealed class EfPractitionerProfileRepository : IPractitionerProfileRepository
{
    private readonly PractitionerDbContext _db;

    public EfPractitionerProfileRepository(PractitionerDbContext db) => _db = db;

    public Task<PractitionerProfile?> FindAsync(PractitionerProfileId id, CancellationToken cancellationToken)
        => _db.PractitionerProfiles.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    public Task<PractitionerProfile?> FindByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => _db.PractitionerProfiles.FirstOrDefaultAsync(p => p.ActorId == actorId, cancellationToken);

    public Task<PractitionerProfile?> FindBySlugAsync(string slug, CancellationToken cancellationToken)
        => _db.PractitionerProfiles.FirstOrDefaultAsync(p => p.Slug == PractitionerSlug.From(slug), cancellationToken);

    public async Task<IReadOnlyList<PractitionerProfile>> GetByDisciplineAsync(
        string disciplineName, int skip, int take, CancellationToken cancellationToken)
    {
        return await _db.PractitionerProfiles
            .Where(p => p.Disciplines.Any(d => d.Name == disciplineName))
            .OrderBy(p => p.Id)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<PractitionerProfile>> SearchAsync(
        IReadOnlyList<string>? disciplineNames,
        string? elementCluster,
        int skip,
        int take,
        CancellationToken cancellationToken)
    {
        // Disciplines is stored as JSONB — EF Core cannot translate .Contains() on a
        // captured IReadOnlyList inside a JSONB-owned collection query. Load active
        // profiles first, then apply discipline/element filters in memory.
        var active = await _db.PractitionerProfiles
            .Where(p => p.Status == PractitionerStatus.Active)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        IEnumerable<PractitionerProfile> filtered = active;

        if (disciplineNames is { Count: > 0 })
            filtered = filtered.Where(p => p.Disciplines.Any(d => disciplineNames.Contains(d.Name)));

        if (!string.IsNullOrWhiteSpace(elementCluster)
            && Enum.TryParse<DisciplineElement>(elementCluster, ignoreCase: true, out var element))
        {
            filtered = filtered.Where(p => p.Disciplines.Any(d => d.Element == element));
        }

        return filtered
            .OrderBy(p => p.Id.Value)
            .Skip(skip)
            .Take(take)
            .ToList();
    }

    public Task AddAsync(PractitionerProfile profile, CancellationToken cancellationToken)
    {
        _db.PractitionerProfiles.Add(profile);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
