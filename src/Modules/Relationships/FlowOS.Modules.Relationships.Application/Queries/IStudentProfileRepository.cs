// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Queries;

public interface IStudentProfileRepository
{
    Task<StudentProfile?> FindAsync(StudentProfileId id, CancellationToken cancellationToken);
    Task<StudentProfile?> FindByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken);
    // The profiles the one-time offer may reach (never offered, created before the DEC-391 cutoff, both teacher channels closed, active), oldest first, tracked. A bounded batch per call.
    Task<IReadOnlyList<StudentProfile>> GetContactOfferCandidatesAsync(int batchSize, CancellationToken cancellationToken);

    // The offers whose thirty days have run out (Pending, made at or before now - ContactOfferExpiresAfter), oldest first, tracked. A bounded batch per call.
    Task<IReadOnlyList<StudentProfile>> GetContactOffersDueAsync(DateTimeOffset now, int batchSize, CancellationToken cancellationToken);

    Task AddAsync(StudentProfile profile, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
