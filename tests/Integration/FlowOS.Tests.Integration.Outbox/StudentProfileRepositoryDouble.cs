// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Tests.Integration.Outbox;

// #7673 (R8) — the export reads the student profile too. With no profile the store is empty and the archive carries no profile entry; with one it answers for that profile's own actor only.
internal sealed class StudentProfileRepositoryDouble(StudentProfile? profile = null) : IStudentProfileRepository
{
    public Task<StudentProfile?> FindAsync(StudentProfileId id, CancellationToken cancellationToken) => Task.FromResult<StudentProfile?>(null);

    public Task<StudentProfile?> FindByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken) => Task.FromResult(profile is not null && profile.ActorId == actorId ? profile : null);

    public Task<IReadOnlyList<StudentProfile>> GetContactOfferCandidatesAsync(int batchSize, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<StudentProfile>>([]);

    public Task<IReadOnlyList<StudentProfile>> GetContactOffersDueAsync(DateTimeOffset now, int batchSize, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<StudentProfile>>([]);

    public Task AddAsync(StudentProfile profile, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
