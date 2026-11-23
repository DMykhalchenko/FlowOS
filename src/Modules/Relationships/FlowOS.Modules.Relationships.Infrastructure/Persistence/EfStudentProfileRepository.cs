// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence;

public sealed class EfStudentProfileRepository : IStudentProfileRepository
{
    private readonly RelationshipsDbContext _db;

    public EfStudentProfileRepository(RelationshipsDbContext db) => _db = db;

    public Task<StudentProfile?> FindAsync(StudentProfileId id, CancellationToken cancellationToken)
        => _db.StudentProfiles.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    public Task<StudentProfile?> FindByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => _db.StudentProfiles.FirstOrDefaultAsync(p => p.ActorId == actorId, cancellationToken);

    public async Task<IReadOnlyList<StudentProfile>> GetContactOfferCandidatesAsync(int batchSize, CancellationToken cancellationToken)
        => await _db.StudentProfiles
            .Where(p => p.ContactOffer == null && p.Status == StudentStatus.Active && p.CreatedAtUtc < StudentProfile.ContactOfferCutoffUtc && !p.ShareContactPhone && !p.ShareContactEmail)
            .OrderBy(p => p.CreatedAtUtc)
            .Take(batchSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<StudentProfile>> GetContactOffersDueAsync(DateTimeOffset now, int batchSize, CancellationToken cancellationToken)
    {
        var cutoff = now - StudentProfile.ContactOfferExpiresAfter;
        return await _db.StudentProfiles
            .Where(p => p.ContactOffer == ContactOfferState.Pending && p.ContactOfferedAtUtc != null && p.ContactOfferedAtUtc <= cutoff)
            .OrderBy(p => p.ContactOfferedAtUtc)
            .Take(batchSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public Task AddAsync(StudentProfile profile, CancellationToken cancellationToken)
    {
        _db.StudentProfiles.Add(profile);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
