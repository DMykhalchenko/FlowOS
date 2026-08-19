// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence;

internal sealed class EfStudentProfileRepository : IStudentProfileRepository
{
    private readonly RelationshipsDbContext _db;

    public EfStudentProfileRepository(RelationshipsDbContext db) => _db = db;

    public Task<StudentProfile?> FindAsync(StudentProfileId id, CancellationToken cancellationToken)
        => _db.StudentProfiles.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    public Task<StudentProfile?> FindByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => _db.StudentProfiles.FirstOrDefaultAsync(p => p.ActorId == actorId, cancellationToken);

    public Task AddAsync(StudentProfile profile, CancellationToken cancellationToken)
    {
        _db.StudentProfiles.Add(profile);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
