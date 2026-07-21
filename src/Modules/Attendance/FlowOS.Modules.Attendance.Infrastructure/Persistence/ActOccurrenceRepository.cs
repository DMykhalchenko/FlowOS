using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Attendance.Infrastructure.Persistence;

public sealed class ActOccurrenceRepository : IActOccurrenceRepository
{
    private readonly AttendanceDbContext _db;

    public ActOccurrenceRepository(AttendanceDbContext db) => _db = db;

    public Task<ActOccurrence?> FindAsync(ActOccurrenceId id, TenantId tenantId, CancellationToken cancellationToken)
        => _db.ActOccurrences
            .Include(o => o.Parts)
            .FirstOrDefaultAsync(o => o.Id == id && o.TenantId == tenantId, cancellationToken);

    public Task<ActOccurrence?> FindBySlotAsync(SlotId slotId, TenantId tenantId, CancellationToken cancellationToken)
        => _db.ActOccurrences
            .Include(o => o.Parts)
            .FirstOrDefaultAsync(o => o.SlotId == slotId && o.TenantId == tenantId, cancellationToken);

    // Self-scoped: only acts where the caller was present reach the result, so the inbox load grows
    // with the caller's own attendance, not total studio throughput. Owned _issuedSignals load
    // automatically; only _parts needs an explicit Include. The window and per-edge eligibility are
    // decided by the aggregate (PendingReflectionEdgesFor).
    public async Task<TenantId?> FindTenantOfAsync(ActOccurrenceId id, CancellationToken cancellationToken)
    {
        var tenantId = await _db.ActOccurrences
            .Where(o => o.Id == id)
            .Select(o => (TenantId?)o.TenantId)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        return tenantId;
    }

    public async Task<IReadOnlyList<ActOccurrence>> FindSealedWithinReflectionWindowAsync(TenantId tenantId, TrustSubjectRef self, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var windowOpensAfter = now - ActOccurrence.ReflectionWindow;
        return await _db.ActOccurrences
            .Include(o => o.Parts)
            .Where(o => o.TenantId == tenantId
                && o.Status == OccurrenceStatus.Sealed
                && o.SealedAt >= windowOpensAfter
                && o.Parts.Any(p => p.Fulfilment == PartFulfilment.Present && p.Subject == self))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    // Cross-tenant by design (#2601), like the tallies below: the person's own question, asked of every
    // studio they were present in. IssuedSignals needs no Include — it is an owned collection (OwnsMany),
    // which EF loads with the aggregate; the pending-edge check reads it to drop acts already answered.
    public async Task<IReadOnlyList<ActOccurrence>> FindSealedWithinReflectionWindowForSubjectAsync(TrustSubjectRef self, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var windowOpensAfter = now - ActOccurrence.ReflectionWindow;
        return await _db.ActOccurrences
            .Include(o => o.Parts)
            // #3161 — any part for this subject, not only a Present one. A timed-out participant's part is
            // NotFulfilled, and it is self-attestable within the window (IsSelfAttestableBy); filtering to
            // Present here would drop it before the handler could offer the closing-form door. A sealed act
            // has no Pending parts (Seal refuses them), so this is Present or NotFulfilled either way; the
            // handler makes the precise per-act decision (pending edges vs self-attestable vs neither).
            .Where(o => o.Status == OccurrenceStatus.Sealed
                && o.SealedAt >= windowOpensAfter
                && o.Parts.Any(p => p.Subject == self))
            .ToListAsync(cancellationToken)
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

    // #2093 — mirrors CountConductedBySubjectAsync's scoping, grouped by Discipline instead of counted
    // flat. Null-discipline occurrences are excluded (nothing to attribute the practice volume to).
    public async Task<IReadOnlyDictionary<string, int>> GetConductedDisciplineDistributionAsync(TrustSubjectRef subject, CancellationToken cancellationToken)
    {
        var rows = await _db.ActOccurrences
            .Where(o => o.Status == OccurrenceStatus.Sealed
                && o.Discipline != null
                && o.Parts.Any(p => p.Subject == subject
                    && p.Fulfilment == PartFulfilment.Present
                    && (p.Role == ActRole.Teacher || p.Role == ActRole.Host)))
            .GroupBy(o => o.Discipline)
            .Select(g => new { Discipline = g.Key!, Count = g.Count() })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows.ToDictionary(r => r.Discipline, r => r.Count);
    }

    // #2093 — mirrors CountAttendedBySubjectAsync's scoping, grouped by Discipline.
    public async Task<IReadOnlyDictionary<string, int>> GetAttendedDisciplineDistributionAsync(TrustSubjectRef subject, CancellationToken cancellationToken)
    {
        var rows = await _db.ActOccurrences
            .Where(o => o.Status == OccurrenceStatus.Sealed
                && o.Discipline != null
                && o.Parts.Any(p => p.Subject == subject
                    && p.Fulfilment == PartFulfilment.Present
                    && p.Role == ActRole.Student))
            .GroupBy(o => o.Discipline)
            .Select(g => new { Discipline = g.Key!, Count = g.Count() })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows.ToDictionary(r => r.Discipline, r => r.Count);
    }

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
            .OrderByDescending(o => o.SealedAt)
            .Take(limit)
            .Select(o => new { o.SlotId, o.TenantId, o.SealedAt })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows.Select(r => new SealedOccurrenceRef(r.SlotId.Value, r.TenantId.Value, r.SealedAt!.Value)).ToList();
    }

    // Newest sealed occurrences the subject conducted as Teacher or Host. Mirrors CountConducted.
    public async Task<IReadOnlyList<SealedOccurrenceRef>> ListConductedBySubjectAsync(TrustSubjectRef subject, int limit, CancellationToken cancellationToken)
    {
        var rows = await _db.ActOccurrences
            .Where(o => o.Status == OccurrenceStatus.Sealed
                && o.Parts.Any(p => p.Subject == subject
                    && p.Fulfilment == PartFulfilment.Present
                    && (p.Role == ActRole.Teacher || p.Role == ActRole.Host)))
            .OrderByDescending(o => o.SealedAt)
            .Take(limit)
            .Select(o => new { o.SlotId, o.TenantId, o.SealedAt })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows.Select(r => new SealedOccurrenceRef(r.SlotId.Value, r.TenantId.Value, r.SealedAt!.Value)).ToList();
    }

    // DEC-059 — feeds OccurrenceTimeoutService. System-wide (no TenantId filter — the sweep runs once
    // for the whole platform, not per tenant).
    //
    // #3143 — the grace is measured from EXPECTEDENDAT, not OpenedAt. OpenedAt was only ever an
    // approximation of the class end (DEC-059 accepted it because no real end-time existed); #3087 added
    // ExpectedEndAt, and under clock-driven opening (#3142) OpenedAt is the moment the SWEEP opened the
    // class — which can be long after it ended — so anchoring on it would delay or skip the timeout.
    // ExpectedEndAt <= cutoff now reads literally as DEC-059's "slot end-time + grace has passed."
    // Closing is swept alongside Open: a class that reached its end (advanced to Closing) but was never
    // sealed must still time out, or it blocks the reflection inbox exactly as a stuck Open one would.
    public async Task<IReadOnlyList<OpenOccurrenceRef>> FindOpenPastGraceAsync(DateTimeOffset cutoff, CancellationToken cancellationToken)
    {
        var rows = await _db.ActOccurrences
            .Where(o => (o.Status == OccurrenceStatus.Open || o.Status == OccurrenceStatus.Closing)
                && o.ExpectedEndAt <= cutoff)
            .Select(o => new { o.Id, o.TenantId })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows.Select(r => new OpenOccurrenceRef(r.Id.Value, r.TenantId.Value)).ToList();
    }

    public async Task AddAsync(ActOccurrence occurrence, CancellationToken cancellationToken)
        => await _db.ActOccurrences.AddAsync(occurrence, cancellationToken).ConfigureAwait(false);

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
