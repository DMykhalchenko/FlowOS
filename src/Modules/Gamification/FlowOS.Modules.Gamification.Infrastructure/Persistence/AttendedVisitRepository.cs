// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Gamification.Infrastructure.Persistence;

public sealed class AttendedVisitRepository : IAttendedVisitRepository
{
    private readonly GamificationDbContext _db;

    public AttendedVisitRepository(GamificationDbContext db) => _db = db;

    public async Task<IReadOnlyList<AttendedVisit>> GetByOccurrenceAsync(Guid occurrenceId, CancellationToken cancellationToken)
        => await _db.AttendedVisits.Where(v => v.OccurrenceId == occurrenceId).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<DateTimeOffset>> GetAttendedAtAsync(RewardOwner owner, GamificationSubject subject, CancellationToken cancellationToken)
        => await _db.AttendedVisits
            .AsNoTracking()
            .Where(v => v.OwnerKind == owner.Kind && v.OwnerId == owner.Id
                && v.SubjectKind == subject.Kind && v.SubjectId == subject.Id
                && v.VoidedAt == null)
            .Select(v => v.AttendedAt)
            .ToListAsync(cancellationToken);

    public Task<int> CountLiveAsync(TenantId? tenantId, GamificationSubject subject, CancellationToken cancellationToken)
        => _db.AttendedVisits.CountAsync(
            v => v.TenantId == tenantId && v.SubjectKind == subject.Kind && v.SubjectId == subject.Id && v.VoidedAt == null,
            cancellationToken);

    public async Task<IReadOnlyList<AttendedVisit>> GetLiveBySubjectAsync(GamificationSubject subject, CancellationToken cancellationToken)
        => await _db.AttendedVisits
            .AsNoTracking()
            .Where(v => v.SubjectKind == subject.Kind && v.SubjectId == subject.Id && v.VoidedAt == null)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlySet<Guid>> GetRecordedOccurrenceIdsAsync(CancellationToken cancellationToken)
        => (await _db.AttendedVisits.AsNoTracking().Select(v => v.OccurrenceId).Distinct().ToListAsync(cancellationToken)).ToHashSet();

    public async Task<IReadOnlyList<AttendedVisit>> GetHeldByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => await _db.AttendedVisits
            .Where(v => v.SubjectKind == GamificationSubjectKind.PlatformActor && v.SubjectId == actorId.Value)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<AttendedVisit>> GetOwnedByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => await _db.AttendedVisits
            .Where(v => v.OwnerKind == RewardOwnerKind.Practitioner && v.OwnerId == actorId.Value)
            .ToListAsync(cancellationToken);

    public Task<bool> ExistsBySourceAsync(TenantId? tenantId, GamificationSubject subject, string source, CancellationToken cancellationToken)
        => _db.AttendedVisits.AnyAsync(
            v => v.TenantId == tenantId && v.SubjectKind == subject.Kind && v.SubjectId == subject.Id && v.Source == source, cancellationToken);

    public Task AddAsync(AttendedVisit visit, CancellationToken cancellationToken)
    {
        _db.AttendedVisits.Add(visit);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => GamificationSave.SaveAsync(_db, cancellationToken);
}
