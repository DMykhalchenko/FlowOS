// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Queries;

public interface IStudentProfileRepository
{
    Task<StudentProfile?> FindAsync(StudentProfileId id, CancellationToken cancellationToken);
    Task<StudentProfile?> FindByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken);
    Task AddAsync(StudentProfile profile, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
