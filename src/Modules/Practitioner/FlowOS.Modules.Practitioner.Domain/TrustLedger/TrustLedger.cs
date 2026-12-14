// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Practitioner.Domain.TrustLedger;

// Constitutional invariants (TRC-TRUST-ECONOMY-001, DEC-017, DEC-023):
// §1 Acts only        — balance changes only through AppendActEntry; no background corrections.
// §2 Shared act       — signaller must be a listed subject; system may not call AppendActEntry.
// §3 No subjectivity  — system records the act; only participant calls trigger trust change.
// §4 Non-convertible  — no method converts balance to money or services.
// §5 Non-negative     — floor is zero, applied to the aggregated Balance; a single entry may carry
//                       a negative EffectiveDelta (TrustDelta).
// §6 Immutable ledger — entries are append-only; no update or delete path exists.
// §7 Privacy default  — balance is derivable; raw entry list is not publicly exposed.
[RetainedOnErasure("DEC-054/DEC-055: the entries are append-only by trigger and are anonymised, never deleted")]
public sealed class TrustLedger : IPlatformOwned, IHasDomainEvents
{
    private readonly List<TrustLedgerEntry> _entries = [];
    private readonly List<object> _domainEvents = [];

    public TrustLedgerId Id { get; private set; }

    // IPlatformOwned — this ledger belongs to a platform actor, not a tenant.
    public PlatformActorId ActorId { get; private set; }

    // §5 §7 — balance derived on demand, floored at zero on the aggregate (never per entry, so a
    // negative entry always has full effect up to that floor).
    public decimal Balance => Math.Max(0m, SignedSum);

    // The UNFLOORED total. Below the floor the sum is carried, not absorbed (DEC-078/DEC-079): later
    // positive acts repay it before Balance moves again. Carry is commutative, whereas a running floor
    // — Aggregate(0m, (b, e) => Math.Max(0m, b + e.EffectiveDelta)) — would make the balance depend on
    // the order entries were SAVED in, and OccurredAt is stamped at append time, so the same multiset of
    // reflections would score differently by whichever student opened their phone first.
    //
    // §7 — self-only, and only because carry is otherwise INVISIBLE: at a signed sum of −5 the owner's
    // next five kept acts move nothing on screen and no surface could say why (#4030). Balance stays the
    // public number and never goes negative; nothing outside the owner's own view may read this.
    public decimal SignedSum => _entries.Sum(e => e.EffectiveDelta);

    // Aggregated count — safe to expose publicly (§7: count ≠ raw history).
    public int EntryCount => _entries.Count;

    // §7 — raw entries visible to the owner only; never exposed on public surfaces.
    public IReadOnlyList<TrustLedgerEntry> Entries => _entries.AsReadOnly();

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    // Required by EF Core for materialization.
    private TrustLedger() { }

    private TrustLedger(TrustLedgerId id, PlatformActorId actorId)
    {
        Id = id;
        ActorId = actorId;
    }

    public static TrustLedger Open(PlatformActorId actorId) =>
        new(TrustLedgerId.New(), actorId);

    // §1 §2 §3 — the only path to changing balance; enforces the shared-act invariant.
    // D3: `baseDelta`/`multiplier`/`weightVersion` are resolved by the application handler from
    // governed config (never caller-supplied); the aggregate only appends and enforces invariants.
    public void AppendActEntry(
        TrustActType actType,
        TrustDelta baseDelta,
        TrustMultiplier multiplier,
        TrustSubjectRef signaller,
        IReadOnlyList<TrustSubjectRef> subjects,
        WeightConfigVersion weightVersion,
        // DEC-050 (the tag; its glow half is DEC-077's) — optional per-discipline tag (name only); null for non-discipline acts.
        string? disciplineName = null,
        // DEC-041 — optional role/edge-kind of the originating act; null until M7 emits role-tagged acts.
        ActRole? role = null,
        TrustEdgeKind? edgeKind = null)
    {
        // §2 — signaller must be a direct subject of this act.
        if (!subjects.Contains(signaller))
            throw new InvalidOperationException("trust.signaller_must_be_participant");

        // §2 — a shared act needs at least two distinct subjects.
        if (subjects.Distinct().Count() < 2)
            throw new InvalidOperationException("trust.shared_act_requires_two_participants");

        // DEC-027 — M is neutral (1.0) until community governance; reject anything else (e.g. default).
        if (multiplier.Value != 1.0m)
            throw new InvalidOperationException("trust.multiplier_not_neutral");

        // DEC-022 — never persist the reserved erasure sentinel (Guid.Empty / a default ref) as a
        // live subject. From() guards live construction; this also closes the default-struct bypass.
        if (signaller.Opaque == Guid.Empty || subjects.Any(s => s.Opaque == Guid.Empty))
            throw new InvalidOperationException("trust.subject_must_be_opaque");

        var entry = new TrustLedgerEntry(
            TrustLedgerEntryId.New(),
            actType,
            baseDelta.Value,
            multiplier.Value,
            [.. subjects],
            signaller,
            DateTimeOffset.UtcNow,
            weightVersion,
            string.IsNullOrWhiteSpace(disciplineName) ? null : disciplineName.Trim(),
            role,
            edgeKind);

        // §6 — append only; no entry is ever removed from _entries.
        _entries.Add(entry);

        _domainEvents.Add(new ActEntryAppended(
            Id, entry.Id, ActorId, new TrustDelta(entry.EffectiveDelta), entry.WeightVersion, entry.OccurredAt));
    }

    public void ClearDomainEvents() => _domainEvents.Clear();
}
