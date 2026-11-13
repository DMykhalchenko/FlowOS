// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Application.Queries;

// #7398 — the attended-visit ledger. Every read by subject matches the subject's Kind AND its Id, and every read by owner the owner's Kind
// AND its Id: a CRM ClientId, a PlatformActorId and a TenantId may share one Guid (ADR-0019).
public interface IAttendedVisitRepository
{
    // Every visit recorded for one class, voided ones included — what a reconcile of that class compares against.
    Task<IReadOnlyList<AttendedVisit>> GetByOccurrenceAsync(Guid occurrenceId, CancellationToken cancellationToken);

    // When the subject's live (not voided) visits to the owner's classes were held — what an owner's counting rule counts.
    Task<IReadOnlyList<DateTimeOffset>> GetAttendedAtAsync(RewardOwner owner, GamificationSubject subject, CancellationToken cancellationToken);

    // The subject's live visits under one tenant scope (null = the classes of teachers with no studio) — what an achievement counts, since an
    // achievement is held per (tenant, subject) and not per owner.
    Task<int> CountLiveAsync(TenantId? tenantId, GamificationSubject subject, CancellationToken cancellationToken);

    // #7335 — the subject's live visits to anyone's classes: the personal streak of «Навчання» and the owners the person has attended.
    Task<IReadOnlyList<AttendedVisit>> GetLiveBySubjectAsync(GamificationSubject subject, CancellationToken cancellationToken);

    // #10291 — every class that already has a visit (live or replayed, voided included): what the history replay skips.
    Task<IReadOnlySet<Guid>> GetRecordedOccurrenceIdsAsync(CancellationToken cancellationToken);

    // For the account merge (DEC-137 §4): the visits the actor made, and the visits to the classes the actor owns as a teacher.
    Task<IReadOnlyList<AttendedVisit>> GetHeldByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    Task<IReadOnlyList<AttendedVisit>> GetOwnedByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    Task<bool> ExistsBySourceAsync(TenantId? tenantId, GamificationSubject subject, string source, CancellationToken cancellationToken);

    Task AddAsync(AttendedVisit visit, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
