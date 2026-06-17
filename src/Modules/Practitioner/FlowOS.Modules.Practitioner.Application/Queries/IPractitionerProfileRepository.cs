using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;

namespace FlowOS.Modules.Practitioner.Application.Queries;

public interface IPractitionerProfileRepository
{
    Task<PractitionerProfile?> FindAsync(PractitionerProfileId id, CancellationToken cancellationToken);
    Task<PractitionerProfile?> FindByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken);
    Task<PractitionerProfile?> FindBySlugAsync(string slug, CancellationToken cancellationToken);
    Task<IReadOnlyList<PractitionerProfile>> GetByDisciplineAsync(string disciplineName, int skip, int take, CancellationToken cancellationToken);
    Task<IReadOnlyList<PractitionerProfile>> SearchAsync(IReadOnlyList<string>? disciplineNames, string? elementCluster, int skip, int take, CancellationToken cancellationToken);
    Task AddAsync(PractitionerProfile profile, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
