// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Queries;

public interface IActOccurrenceRepository
{
    Task<ActOccurrence?> FindAsync(ActOccurrenceId id, TenantId? tenantId, CancellationToken cancellationToken);

    // WHICH STUDIO THIS ACT BELONGED TO (#2595). Deliberately NOT tenant-scoped: it is the one question
    // whose answer IS the tenant, and it exists because a person is not owned by a studio.
    //
    // A student is a PLATFORM user and holds no tenant (anti-capture, Article II) — so a surface that
    // demanded a tenant claim from them demanded the one thing the domain guarantees they will never
    // have, and the trust-reflection form was unreachable by every person it was written for. The ACT
    // knows its studio; ask the act.
    //
    // This widens nothing: the id is an unguessable GUID, and every reflection still requires the caller
    // to have been PRESENT in the act (PendingReflectionEdgesFor refuses otherwise). Presence, not
    // tenancy, is what authorises a reflection.
    Task<TenantId?> FindTenantOfAsync(ActOccurrenceId id, CancellationToken cancellationToken);

    // The class (slot) of many occurrences in one read, for a display that says where a person came to a teacher (#7488, #7489). An occurrence that does not exist is absent from the result.
    Task<IReadOnlyDictionary<Guid, Guid>> FindSlotsOfAsync(IReadOnlyCollection<Guid> occurrenceIds, CancellationToken cancellationToken);
    /// <summary>The slot of the occurrence each participant part belongs to (part id → slot id), in any tenant; for ids the caller owns.</summary>
    Task<IReadOnlyDictionary<Guid, Guid>> FindSlotsOfPartsAsync(IReadOnlyCollection<Guid> partIds, CancellationToken cancellationToken);
    Task<ActOccurrence?> FindBySlotAsync(SlotId slotId, TenantId? tenantId, CancellationToken cancellationToken);

    // #6460 — batch twin of FindBySlotAsync for a picker that must know many slots' roster state at once
    // (checkout's class picker) without loading each occurrence's full Parts/roster composition. A slot
    // absent from the result has never been opened — the same "null = not opened" contract FindBySlotAsync
    // already uses, just carried as absence-from-dictionary instead of a null aggregate.
    Task<IReadOnlyDictionary<Guid, OccurrenceStatus>> FindStatusesBySlotIdsAsync(
        IReadOnlyCollection<SlotId> slotIds, TenantId? tenantId, CancellationToken cancellationToken);

    // DEC-148 rule 2 — the occurrence holding this part. A walk-in's payment order is keyed by its part id, the
    // one handle that survives an account merge (DEC-137 re-points the subject, never the part).
    Task<ActOccurrence?> FindByPartAsync(ParticipantPartId partId, TenantId tenantId, CancellationToken cancellationToken);
    Task<IReadOnlyList<ActOccurrence>> FindSealedWithinReflectionWindowAsync(TenantId tenantId, TrustSubjectRef self, DateTimeOffset now, CancellationToken cancellationToken);

    // The same window, across EVERY studio the person practises in (#2601) — no TenantId filter, for the
    // same reason the tallies above have none: a person is not owned by a studio, and the classes they
    // attend this week may be at three of them. The tenant-scoped read above answers "for THIS studio",
    // which is a question only a studio ever asks; the feed asks the person's own question — "what still
    // wants an answer from me?" — and that question has no tenant.
    Task<IReadOnlyList<ActOccurrence>> FindSealedWithinReflectionWindowForSubjectAsync(TrustSubjectRef self, DateTimeOffset now, CancellationToken cancellationToken);

    // Cross-tenant counts partitioned strictly by subject (#1753) — no TenantId filter.
    Task<int> CountConductedBySubjectAsync(TrustSubjectRef subject, CancellationToken cancellationToken);

    /// <summary>
    /// The same tally as <see cref="CountConductedBySubjectAsync"/>, for many subjects in one query.
    /// Subjects with no conducted occurrence are ABSENT from the result rather than present with 0 —
    /// the caller decides what nothing means, and for a reputation surface that is "say nothing"
    /// rather than "say zero" (#2818).
    /// </summary>
    Task<IReadOnlyDictionary<TrustSubjectRef, int>> CountConductedBySubjectsAsync(
        IReadOnlyCollection<TrustSubjectRef> subjects, CancellationToken cancellationToken);
    Task<int> CountAttendedBySubjectAsync(TrustSubjectRef subject, CancellationToken cancellationToken);

    // #4018 — every sealed occurrence carrying a discipline, across every tenant: the full history the
    // one-time DisciplineMastery backfill replays through RecordDisciplineMasteryIncrementHandler, the
    // same handler OccurrenceSealedMasteryHandler calls live. System-wide, not subject-scoped — the
    // backfill runs once for the whole platform, not per actor.
    Task<IReadOnlyList<ActOccurrence>> FindAllSealedWithDisciplineAsync(CancellationToken cancellationToken);

    // #10291 (DEC-404) — the id of every occurrence sealed before the instant, across every tenant: what the one-time replay of the
    // attended-visit history walks. Ids only; each is then read through GetSealedStudentPresenceQuery, the same read the live path uses.
    Task<IReadOnlyList<ActOccurrenceId>> ListSealedIdsAsync(DateTimeOffset sealedBefore, CancellationToken cancellationToken);
    // #7555 — «Активність» of the operator's studios list (D34-S1): when each of these spaces last SEALED a class (a class that was held and closed).
    // Cross-tenant by design, scoped by the ids the caller passes; a space with none is absent. Default member so the test fakes stay unchanged.
    Task<IReadOnlyDictionary<TenantId, DateTimeOffset>> LastSealedAtForTenantsAsync(IReadOnlyCollection<TenantId> tenants, CancellationToken cancellationToken)
        => throw new NotSupportedException("LastSealedAtForTenantsAsync must be implemented by the real repository.");

    // DEC-059 — occurrences still Open at/before the cutoff (OpenedAt &lt;= cutoff), for
    // OccurrenceTimeoutService to seal via TimeoutSealActOccurrenceCommand. System-wide (all tenants) —
    // the timeout sweep is not tenant-scoped.
    Task<IReadOnlyList<OpenOccurrenceRef>> FindOpenPastGraceAsync(DateTimeOffset cutoff, CancellationToken cancellationToken);

    // Cross-tenant lists (newest first, capped by limit) partitioned strictly by subject (#1753) —
    // the ref carries only slot/tenant/sealed-at; Scheduling supplies the display detail per slot.
    Task<IReadOnlyList<SealedOccurrenceRef>> ListAttendedBySubjectAsync(TrustSubjectRef subject, int limit, CancellationToken cancellationToken);
    Task<IReadOnlyList<SealedOccurrenceRef>> ListConductedBySubjectAsync(TrustSubjectRef subject, int limit, CancellationToken cancellationToken);

    // #8286 — every (subject, slot) in which a Student was Present at a SEALED occurrence of this tenant. A flat
    // read of the studio's whole attended history, NOT a per-subject query: an IN list over Parts.Subject (a
    // value-converted struct in an owned collection) fails inside Npgsql at query-compile time (see
    // CountConductedBySubjectsAsync), so the caller filters the rows against its own clients instead.
    Task<IReadOnlyList<StudentVisitRef>> ListStudentVisitsInTenantAsync(TenantId tenantId, CancellationToken cancellationToken);

    // #7462 (DEC-268, D25-O3/O5/O6) — for each of these slots of THIS tenant that has a SEALED occurrence, how many Students were Present. A slot never opened or not yet sealed is ABSENT from the result:
    // it has no closed class to count, and the overview says nothing for it rather than a zero. Counts only — no subject leaves Attendance. A default member, so the test doubles of this interface need no change.
    Task<IReadOnlyDictionary<Guid, int>> CountPresentStudentsBySlotsAsync(TenantId? tenantId, IReadOnlyCollection<Guid> slotIds, CancellationToken cancellationToken)
        => throw new NotSupportedException();

    // #7463 (DEC-269) — who was Present, one ref per student per slot, at the SEALED occurrences of these slots of this tenant (null = the classes with no studio, DEC-364). The leader's overview reads it for the classes that are
    // their own, to tell a student's first visit from a later one. A default member, so the test doubles of this interface need no change.
    Task<IReadOnlyList<StudentVisitRef>> ListPresentStudentsBySlotsAsync(TenantId? tenantId, IReadOnlyCollection<Guid> slotIds, CancellationToken cancellationToken)
        => throw new NotSupportedException();

    // #9277 — the slots of THIS tenant's sealed occurrences where this one subject was Present as a Student. One
    // subject per call (an equality on Parts.Subject translates; an IN list does not — see above), so a caller that
    // knows a person under two subjects asks twice and merges by slot.
    Task<IReadOnlyList<Guid>> ListAttendedSlotIdsBySubjectInTenantAsync(TenantId tenantId, TrustSubjectRef subject, CancellationToken cancellationToken);

    // #6092, DEC-137 §4 — every still-open (Open or Closing, never Sealed/Abandoned) occurrence where
    // this subject holds a part, for the account-merge re-point. No TenantId filter, same reasoning as
    // CountConductedBySubjectAsync: a person is not owned by a studio. Returns full mutable aggregates
    // (Parts included), unlike every other TrustSubjectRef-keyed query here, because the caller mutates.
    Task<IReadOnlyList<ActOccurrence>> FindOpenOrClosingByParticipantSubjectAsync(TrustSubjectRef subject, CancellationToken cancellationToken);

    Task AddAsync(ActOccurrence occurrence, CancellationToken cancellationToken);

    // #8658 (AUD-ATT-003) — commit a NEW occurrence; false when another writer already opened the same
    // (tenant, slot) — a null tenant included, DEC-364. The existence check in front of an open is a read, and
    // nothing serialises two openers between it and the insert, so the loser reaches uq_act_occurrences_tenant_slot.
    // The Application layer cannot name a 23505 (no Npgsql here), so the translation lives behind this interface and
    // each caller turns false into its own answer: AlreadyOpen for the sweep, act.occurrence_already_open for a host.
    Task<bool> TryAddAsync(ActOccurrence occurrence, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
