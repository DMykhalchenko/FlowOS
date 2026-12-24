// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FlowOS.Modules.Attendance.Infrastructure.Persistence;

public sealed class ActOccurrenceRepository : IActOccurrenceRepository
{
    private const string TenantSlotIndexName = "uq_act_occurrences_tenant_slot";

    private readonly AttendanceDbContext _db;

    public ActOccurrenceRepository(AttendanceDbContext db) => _db = db;

    // #6243 — every aggregate load reads THREE collections: Parts (Include) plus the owned IssuedSignals
    // and ComposedLedgerEdges. As one joined query that is a cartesian product — Parts x IssuedSignals x
    // ComposedLedgerEdges rows where the stored data is their SUM — and the last two each grow with the
    // number of participant pairs, so a sealed, reflected-on class multiplies fast. Split loading issues
    // one query per collection instead. The cost is snapshot consistency: under READ COMMITTED a write
    // committed between those statements can pair the parent row with newer children. Accepted here
    // because the row version (xmin, #8652) refuses a save that updates the occurrence row after it moved on, so
    // a stale pairing is caught at the write whenever the save also updates that row (a save that only inserts
    // child rows leaves xmin alone), and the one dedup that matters (a signal per signaller/subject/edge) is backed by
    // a unique index. Each follow-up query re-applies the row limit, so EF warns about an unordered one
    // (RowLimitingOperationWithoutOrderByWarning) even when, as in the two finds below, the filter is
    // already unique — hence their OrderBy(Id).
    private IQueryable<ActOccurrence> Aggregates => _db.ActOccurrences.Include(o => o.Parts).AsSplitQuery();

#if NET11_0_OR_GREATER
    private const int SplitReadAttempts = 3;
#endif

    // #11863 — EF 11 refuses a split read whose parent and child rows no longer correlate, and recommends running it
    // again. What the failed attempt had already tracked goes first: identity resolution would hand it back as it was.
    private async Task<T> ReadAsync<T>(Func<Task<T>> read)
    {
#if NET11_0_OR_GREATER
        for (var attempt = 1; attempt < SplitReadAttempts; attempt++)
        {
            var trackedBefore = _db.ChangeTracker.Entries().Select(e => e.Entity).ToHashSet(ReferenceEqualityComparer.Instance);
            try
            {
                return await read().ConfigureAwait(false);
            }
            catch (DbQueryConcurrencyException)
            {
                foreach (var entry in _db.ChangeTracker.Entries().Where(e => !trackedBefore.Contains(e.Entity)).ToList())
                {
                    entry.State = EntityState.Detached;
                }
            }
        }
#endif
        return await read().ConfigureAwait(false);
    }

    // A null tenant asks for the occurrence of a class with no studio (DEC-364): it is NULL = NULL here, never 'any tenant', so a tenant-scoped
    // caller still cannot reach one and a studio-less caller cannot reach a studio's.
    public Task<ActOccurrence?> FindAsync(ActOccurrenceId id, TenantId? tenantId, CancellationToken cancellationToken)
        => ReadAsync(() => Aggregates
            .Where(o => o.Id == id && o.TenantIdOrNull == tenantId)
            .OrderBy(o => o.Id)
            .FirstOrDefaultAsync(cancellationToken));

    public Task<ActOccurrence?> FindBySlotAsync(SlotId slotId, TenantId? tenantId, CancellationToken cancellationToken)
        => ReadAsync(() => Aggregates
            .Where(o => o.SlotId == slotId && o.TenantIdOrNull == tenantId && o.Status != OccurrenceStatus.Moved)
            .OrderBy(o => o.Id)
            .FirstOrDefaultAsync(cancellationToken));

    public Task<ActOccurrence?> FindByPartAsync(ParticipantPartId partId, TenantId tenantId, CancellationToken cancellationToken)
        => ReadAsync(() => Aggregates
            .Where(o => o.TenantIdOrNull == tenantId && o.Parts.Any(p => p.Id == partId))
            .OrderBy(o => o.Id)
            .FirstOrDefaultAsync(cancellationToken));

    // #6460 — a flat SlotId/Status projection, not Aggregates: the checkout picker needs only the status
    // per slot, and loading every candidate occurrence's Parts (plus the two owned collections split-query
    // pulls alongside them, see the Aggregates comment above) to answer that would be the exact cost this
    // batch call exists to avoid. `ids.Contains(s.Id)` over a value-converted struct id is the same shape
    // ScheduleSlotRepository.GetByIdsAsync already translates cleanly (unlike Contains over Parts.Subject,
    // a converted value nested in an owned collection — see CountConductedBySubjectsAsync below).
    public async Task<IReadOnlyDictionary<Guid, OccurrenceStatus>> FindStatusesBySlotIdsAsync(
        IReadOnlyCollection<SlotId> slotIds, TenantId? tenantId, CancellationToken cancellationToken)
    {
        // An empty set is a legitimate caller state (an empty picker window), and `WHERE SlotId IN ()` is not.
        if (slotIds.Count == 0) return new Dictionary<Guid, OccurrenceStatus>();

        var rows = await _db.ActOccurrences
            .Where(o => o.TenantIdOrNull == tenantId && slotIds.Contains(o.SlotId) && o.Status != OccurrenceStatus.Moved)
            .Select(o => new { o.SlotId, o.Status })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows.ToDictionary(r => r.SlotId.Value, r => r.Status);
    }

    // Self-scoped: only acts where the caller was present reach the result, so the inbox load grows
    // with the caller's own attendance, not total studio throughput. Owned _issuedSignals load
    // automatically; only _parts needs an explicit Include. The window and per-edge eligibility are
    // decided by the aggregate (PendingReflectionEdgesFor).
    public async Task<TenantId?> FindTenantOfAsync(ActOccurrenceId id, CancellationToken cancellationToken)
    {
        var tenantId = await _db.ActOccurrences
            .Where(o => o.Id == id)
            .Select(o => o.TenantIdOrNull)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        return tenantId;
    }

    public async Task<IReadOnlyDictionary<Guid, Guid>> FindSlotsOfAsync(IReadOnlyCollection<Guid> occurrenceIds, CancellationToken cancellationToken)
    {
        if (occurrenceIds.Count == 0)
            return new Dictionary<Guid, Guid>();

        var ids = occurrenceIds.Select(i => new ActOccurrenceId(i)).ToList();
        var rows = await _db.ActOccurrences
            .Where(o => ids.Contains(o.Id))
            .Select(o => new { o.Id, o.SlotId })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows.ToDictionary(r => r.Id.Value, r => r.SlotId.Value);
    }

    public async Task<IReadOnlyDictionary<Guid, Guid>> FindSlotsOfPartsAsync(IReadOnlyCollection<Guid> partIds, CancellationToken cancellationToken)
    {
        if (partIds.Count == 0)
            return new Dictionary<Guid, Guid>();

        var ids = partIds.Distinct().Select(i => new ParticipantPartId(i)).ToList();
        var rows = await _db.ActOccurrences
            .SelectMany(o => o.Parts, (o, p) => new { PartId = p.Id, o.SlotId })
            .Where(r => ids.Contains(r.PartId))
            .OrderBy(r => r.PartId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows.ToDictionary(r => r.PartId.Value, r => r.SlotId.Value);
    }

    public async Task<IReadOnlyList<ActOccurrence>> FindSealedWithinReflectionWindowAsync(TenantId tenantId, TrustSubjectRef self, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // The window is the aggregate's own (ReflectionWindowOpenAt: anchored on ExpectedEndAt, #3089), not a
        // second spelling of it. Sealed stays a filter of its own: the inbox row names SealedAt and its door
        // (the closing form, IssueTrustSignal) is sealed-only.
        return await ReadAsync(() => Aggregates
            .Where(ActOccurrence.ReflectionWindowOpenAt(now))
            .Where(o => o.TenantIdOrNull == tenantId
                && o.Status == OccurrenceStatus.Sealed
                && o.Parts.Any(p => p.Fulfilment == PartFulfilment.Present && p.Subject == self))
            .ToListAsync(cancellationToken))
            .ConfigureAwait(false);
    }

    // Cross-tenant by design (#2601), like the tallies below: the person's own question, asked of every
    // studio they were present in. IssuedSignals needs no Include — it is an owned collection (OwnsMany),
    // which EF loads with the aggregate; the pending-edge check reads it to drop acts already answered.
    public async Task<IReadOnlyList<ActOccurrence>> FindSealedWithinReflectionWindowForSubjectAsync(TrustSubjectRef self, DateTimeOffset now, CancellationToken cancellationToken)
    {
        return await ReadAsync(() => Aggregates
            .Where(ActOccurrence.ReflectionWindowOpenAt(now))
            // #3161 — any part for this subject, not only a Present one. A timed-out participant's part is
            // NotFulfilled, and it is self-attestable within the window (IsSelfAttestableBy); filtering to
            // Present here would drop it before the handler could offer the closing-form door. A sealed act
            // has no Pending parts (Seal refuses them), so this is Present or NotFulfilled either way; the
            // handler makes the precise per-act decision (pending edges vs self-attestable vs neither).
            .Where(o => o.Status == OccurrenceStatus.Sealed
                && o.Parts.Any(p => p.Subject == self))
            .ToListAsync(cancellationToken))
            .ConfigureAwait(false);
    }

    // Cross-tenant by design (#1753): the tally belongs to the subject, not the studio — no TenantId
    // filter. Each occurrence is counted at most once (Parts.Any), and only sealed acts with a present
    // Teacher/Host part for this subject qualify.
    public Task<int> CountConductedBySubjectAsync(TrustSubjectRef subject, CancellationToken cancellationToken)
        => _db.ActOccurrences
            .CountAsync(o => o.Status == OccurrenceStatus.Sealed
                && o.Parts.Any(p => p.Subject == subject
                    && p.Fulfilment == PartFulfilment.Present
                    && (p.Role == ActRole.Teacher || p.Role == ActRole.Host)),
                cancellationToken);

    // Batch twin of CountConductedBySubjectAsync, for the Discover projection, which resolves many
    // practitioners at once (#2818).
    //
    // It LOOPS the singular query rather than issuing one IN-clause query, and that is a retreat, not a
    // preference. Parts.Subject is a value-converted TrustSubjectRef?, and an IN array over it fails
    // inside Npgsql's type mapping in two different ways depending on how the list is typed —
    // "Expression of type 'TrustSubjectRef' cannot be used for parameter of type
    // 'Nullable<TrustSubjectRef>'" with a non-nullable list, and a MissingMethodException building
    // JsonCollectionOfNullableStructsReaderWriter with a nullable one. Both throw while COMPILING the
    // query, so the failure is not a wrong count — the entire Discover feed fails to load.
    //
    // Neither surfaced in a build or in 941 component tests; both appeared the moment the page was
    // opened against a real Postgres. So this reuses the query that is known to work, and pays N small
    // COUNTs over a bounded practitioner list for it. If that list ever stops being bounded, the fix is
    // a hand-written SQL projection, not another attempt to make EF translate this shape.
    public async Task<IReadOnlyDictionary<TrustSubjectRef, int>> CountConductedBySubjectsAsync(
        IReadOnlyCollection<TrustSubjectRef> subjects, CancellationToken cancellationToken)
    {
        var counts = new Dictionary<TrustSubjectRef, int>();

        foreach (var subject in subjects.Distinct())
        {
            var n = await CountConductedBySubjectAsync(subject, cancellationToken).ConfigureAwait(false);
            if (n > 0)
                counts[subject] = n;
        }

        return counts;
    }

    public Task<int> CountAttendedBySubjectAsync(TrustSubjectRef subject, CancellationToken cancellationToken)
        => _db.ActOccurrences
            .CountAsync(o => o.Status == OccurrenceStatus.Sealed
                && o.Parts.Any(p => p.Subject == subject
                    && p.Fulfilment == PartFulfilment.Present
                    && p.Role == ActRole.Student),
                cancellationToken);

    // #4018 — the full sealed-with-discipline history for the one-time DisciplineMastery backfill. Full
    // aggregates (Parts included) rather than a flat SQL projection over Subject: TrustSubjectRef is a
    // value-converted struct, and this codebase has already hit real EF/Npgsql translation failures
    // pushing it through IN-clauses/GroupBy in SQL (see CountConductedBySubjectsAsync above) — filtering
    // Parts in memory, the same way OccurrenceSealedMasteryHandler already does per occurrence, is the
    // path known to work. One-time backfill; not a hot path.
    public async Task<IReadOnlyDictionary<TenantId, DateTimeOffset>> LastSealedAtForTenantsAsync(
        IReadOnlyCollection<TenantId> tenants, CancellationToken cancellationToken)
    {
        if (tenants.Count == 0)
            return new Dictionary<TenantId, DateTimeOffset>();

        // shortcut: one MAX per space of the page (at most 50), because a TenantId list against the value-converted nullable column (a class with no studio has
        // none) does not translate (it throws against PostgreSQL, found by ActOccurrenceLastSealedAtTests) — upgrade when a caller asks for hundreds at once.
        var last = new Dictionary<TenantId, DateTimeOffset>();
        foreach (var tenant in tenants.Distinct())
        {
            var at = await _db.ActOccurrences
                .Where(o => o.TenantIdOrNull == tenant && o.Status == OccurrenceStatus.Sealed)
                .MaxAsync(o => o.SealedAt, cancellationToken)
                .ConfigureAwait(false);
            if (at is { } found)
                last[tenant] = found;
        }

        return last;
    }

    public async Task<IReadOnlyList<ActOccurrenceId>> ListSealedIdsAsync(DateTimeOffset sealedBefore, CancellationToken cancellationToken)
        => await _db.ActOccurrences
            .AsNoTracking()
            .Where(o => o.Status == OccurrenceStatus.Sealed && o.SealedAt < sealedBefore)
            .Select(o => o.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<ActOccurrence>> FindAllSealedWithDisciplineAsync(CancellationToken cancellationToken)
        => await ReadAsync(() => Aggregates
            .Where(o => o.Status == OccurrenceStatus.Sealed && o.Discipline != null)
            .ToListAsync(cancellationToken))
            .ConfigureAwait(false);

    // Both subject lists below order by ExpectedEndAt — when the class HAPPENED — not SealedAt (#6364).
    // A seal lands whenever the sweep, the host or the timeout gets to it, so seal order put a late-sealed
    // class ahead of every class held after it and the profile read as unordered.
    //
    // Newest sealed occurrences the subject attended as Student. Cross-tenant (#1753), capped to limit.
    // Projects the VO-typed columns, then unwraps to raw Guids in memory (the value-converters don't
    // translate a .Value access into SQL) — Scheduling joins the display detail per SlotId in Web.
    public async Task<IReadOnlyList<SealedOccurrenceRef>> ListAttendedBySubjectAsync(TrustSubjectRef subject, int limit, CancellationToken cancellationToken)
    {
        var rows = await _db.ActOccurrences
            .Where(o => o.Status == OccurrenceStatus.Sealed
                && o.Parts.Any(p => p.Subject == subject
                    && p.Fulfilment == PartFulfilment.Present
                    && p.Role == ActRole.Student))
            .OrderByDescending(o => o.ExpectedEndAt)
            .Take(limit)
            .Select(o => new
            {
                o.SlotId,
                o.TenantIdOrNull,
                o.SealedAt,
                PresentCount = o.Parts.Count(p => p.Role == ActRole.Student && p.Fulfilment == PartFulfilment.Present),
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows.Select(r => new SealedOccurrenceRef(r.SlotId.Value, r.TenantIdOrNull?.Value, r.SealedAt!.Value, r.PresentCount)).ToList();
    }

    public async Task<IReadOnlyList<StudentVisitRef>> ListStudentVisitsInTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        var rows = await _db.ActOccurrences
            .AsNoTracking()
            .Where(o => o.TenantIdOrNull == tenantId && o.Status == OccurrenceStatus.Sealed)
            .SelectMany(
                o => o.Parts.Where(p => p.Role == ActRole.Student && p.Fulfilment == PartFulfilment.Present),
                (o, p) => new { o.SlotId, p.Subject })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows
            .Where(r => r.Subject.HasValue)
            .Select(r => new StudentVisitRef(r.Subject!.Value, r.SlotId.Value))
            .ToList();
    }

    public async Task<IReadOnlyList<StudentVisitRef>> ListPresentStudentsBySlotsAsync(
        TenantId? tenantId, IReadOnlyCollection<Guid> slotIds, CancellationToken cancellationToken)
    {
        if (slotIds.Count == 0)
            return [];

        var wanted = slotIds.Select(id => new SlotId(id)).ToList();
        var rows = await _db.ActOccurrences
            .AsNoTracking()
            .Where(o => o.TenantIdOrNull == tenantId && o.Status == OccurrenceStatus.Sealed && wanted.Contains(o.SlotId))
            .SelectMany(
                o => o.Parts.Where(p => p.Role == ActRole.Student && p.Fulfilment == PartFulfilment.Present),
                (o, p) => new { o.SlotId, p.Subject })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows
            .Where(r => r.Subject.HasValue)
            .Select(r => new StudentVisitRef(r.Subject!.Value, r.SlotId.Value))
            .ToList();
    }

    public async Task<IReadOnlyDictionary<Guid, int>> CountPresentStudentsBySlotsAsync(
        TenantId? tenantId, IReadOnlyCollection<Guid> slotIds, CancellationToken cancellationToken)
    {
        if (slotIds.Count == 0)
            return new Dictionary<Guid, int>();

        var wanted = slotIds.Select(id => new SlotId(id)).ToList();
        var rows = await _db.ActOccurrences
            .AsNoTracking()
            .Where(o => o.TenantIdOrNull == tenantId && o.Status == OccurrenceStatus.Sealed && wanted.Contains(o.SlotId))
            .Select(o => new
            {
                o.SlotId,
                Present = o.Parts.Count(p => p.Role == ActRole.Student && p.Fulfilment == PartFulfilment.Present),
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows.ToDictionary(r => r.SlotId.Value, r => r.Present);
    }

    public async Task<IReadOnlyList<Guid>> ListAttendedSlotIdsBySubjectInTenantAsync(TenantId tenantId, TrustSubjectRef subject, CancellationToken cancellationToken)
    {
        var rows = await _db.ActOccurrences
            .AsNoTracking()
            .Where(o => o.TenantIdOrNull == tenantId
                && o.Status == OccurrenceStatus.Sealed
                && o.Parts.Any(p => p.Subject == subject
                    && p.Fulfilment == PartFulfilment.Present
                    && p.Role == ActRole.Student))
            .Select(o => o.SlotId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows.Select(s => s.Value).Distinct().ToList();
    }

    // Newest sealed occurrences the subject conducted as Teacher or Host. Mirrors CountConducted.
    public async Task<IReadOnlyList<SealedOccurrenceRef>> ListConductedBySubjectAsync(TrustSubjectRef subject, int limit, CancellationToken cancellationToken)
    {
        var rows = await _db.ActOccurrences
            .Where(o => o.Status == OccurrenceStatus.Sealed
                && o.Parts.Any(p => p.Subject == subject
                    && p.Fulfilment == PartFulfilment.Present
                    && (p.Role == ActRole.Teacher || p.Role == ActRole.Host)))
            .OrderByDescending(o => o.ExpectedEndAt)
            .Take(limit)
            .Select(o => new
            {
                o.SlotId,
                o.TenantIdOrNull,
                o.SealedAt,
                PresentCount = o.Parts.Count(p => p.Role == ActRole.Student && p.Fulfilment == PartFulfilment.Present),
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows.Select(r => new SealedOccurrenceRef(r.SlotId.Value, r.TenantIdOrNull?.Value, r.SealedAt!.Value, r.PresentCount)).ToList();
    }

    // DEC-059 — feeds OccurrenceTimeoutService. System-wide (no TenantId filter — the sweep runs once
    // for the whole platform, not per tenant).
    //
    // #3143 — the grace is measured from EXPECTEDENDAT, not OpenedAt. OpenedAt was only ever an
    // approximation of the class end (DEC-059 accepted it because no real end-time existed); #3087 added
    // ExpectedEndAt, and under clock-driven opening (#3142) OpenedAt is the moment the SWEEP opened the
    // class — which can be long after it ended — so anchoring on it would delay or skip the timeout.
    // ExpectedEndAt <= cutoff now reads literally as DEC-059's "slot end-time + grace has passed."
    //
    // #7347 — a class held by an alarm never comes back from here (AlarmHeldSinceUtc is set), and one whose alarm has ended is measured from
    // ExpectedEndAt plus the time it was held. The unclosed-class reminder sweeper reads this same query, so its escalation stays in step.
    // Closing is swept alongside Open: a class that reached its end (advanced to Closing) but was never
    // sealed must still time out, or it blocks the reflection inbox exactly as a stuck Open one would.
    public async Task<IReadOnlyList<OpenOccurrenceRef>> FindOpenPastGraceAsync(DateTimeOffset cutoff, CancellationToken cancellationToken)
    {
        var rows = await _db.ActOccurrences
            .Where(o => (o.Status == OccurrenceStatus.Open || o.Status == OccurrenceStatus.Closing)
                && o.AlarmHeldSinceUtc == null
                && o.ExpectedEndAt + o.AlarmHeldTotal <= cutoff)
            .Select(o => new { o.Id, o.TenantIdOrNull })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows.Select(r => new OpenOccurrenceRef(r.Id.Value, r.TenantIdOrNull?.Value)).ToList();
    }

    // #6092, DEC-137 §4 — same no-TenantId reasoning as CountConductedBySubjectAsync above. The subject is
    // found as a part's subject, as the one who laid a part (RecordedBy) or as the conductor (#8661). Sealed and
    // Abandoned occurrences are excluded by construction: a Sealed act is a published record (out of
    // scope for this step) and an Abandoned one asserts nothing about who was present.
    public async Task<IReadOnlyList<ActOccurrence>> FindOpenOrClosingByParticipantSubjectAsync(TrustSubjectRef subject, CancellationToken cancellationToken)
        => await ReadAsync(() => Aggregates
            .Where(o => (o.Status == OccurrenceStatus.Open || o.Status == OccurrenceStatus.Closing)
                && (o.Conductor == subject
                    || o.Parts.Any(p => p.Subject == subject || p.RecordedBy == subject)))
            .ToListAsync(cancellationToken))
            .ConfigureAwait(false);

    public async Task AddAsync(ActOccurrence occurrence, CancellationToken cancellationToken)
        => await _db.ActOccurrences.AddAsync(occurrence, cancellationToken).ConfigureAwait(false);

    // #8658 — matched on the index NAME, not the bare SQLSTATE: 23505 also covers the other unique indexes on
    // these tables, and answering "already open" for an unrelated one would be a confident lie. The loser's pending
    // changes, including the outbox rows the interceptor staged for its events, are dropped with the tracker so
    // none survives to a later save on this scope; the tracker is the operation's own (ADR-0014).
    public async Task<bool> TryAddAsync(ActOccurrence occurrence, CancellationToken cancellationToken)
    {
        await _db.ActOccurrences.AddAsync(occurrence, cancellationToken).ConfigureAwait(false);
        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg
                                           && pg.ConstraintName == TenantSlotIndexName)
        {
            _db.ChangeTracker.Clear();
            return false;
        }
    }

    // #8652 — the row version turns a lost race into an exception. The loser's pending changes, including its
    // outbox rows, are dropped with the tracker so nothing it staged survives on this scope (and the retry's reload
    // cannot be answered from a stale tracked copy). The tracker is the operation's own: Web clients resolve this
    // context per operation from a fresh scope (ADR-0014), never from the circuit's. The conflict
    // is named in the domain's own vocabulary: a caller that can retry reloads the aggregate and lets the
    // aggregate's guards answer against the winner's state.
    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException)
        {
            _db.ChangeTracker.Clear();
            throw new InvalidOperationException(ActOccurrenceConflict.Code);
        }
    }
}
